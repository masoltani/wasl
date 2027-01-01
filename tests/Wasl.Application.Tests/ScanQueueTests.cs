using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class ScanQueueTests
{
    /// <summary>Horloge qui avance d'une minute à chaque lecture : deux entrées n'ont jamais la même date de création, donc l'ordre de la file est déterministe (les identifiants GUID v7 créés dans la même milliseconde ne se suivent pas).</summary>
    private sealed class TickingClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            _now = _now.AddMinutes(1);
            return _now;
        }
    }

    private sealed class FakeNetwork : INetworkStatus
    {
        public bool IsOnline { get; set; } = true;

        public int Started { get; private set; }

        public event Action? Changed;

        public Task StartAsync(CancellationToken cancellationToken = default)
        {
            Started++;
            return Task.CompletedTask;
        }

        public void Go(bool online)
        {
            IsOnline = online;
            Changed?.Invoke();
        }
    }

    private sealed class FakeExtractor : IReceiptExtractor
    {
        public Queue<ExtractionResult> Results { get; } = new();

        public List<IReadOnlyList<ExtractionImage>> Calls { get; } = [];

        public Task<ExtractionResult> ExtractAsync(ExtractionImage image, CancellationToken cancellationToken = default) =>
            ExtractAsync([image], cancellationToken);

        public Task<ExtractionResult> ExtractAsync(IReadOnlyList<ExtractionImage> images, CancellationToken cancellationToken = default)
        {
            Calls.Add(images);
            return Task.FromResult(Results.Dequeue());
        }
    }

    private static ExtractionResult Success() => new()
    {
        Status = ExtractionStatus.Success,
        Model = "m1",
        PromptVersion = "1",
        Receipt = new ExtractedReceipt
        {
            Header = new ExtractedHeader { Store = "Carrefour", PurchasedAt = "2026-12-05T17:42:00+01:00", TotalCents = 1250 },
            Items = [new ExtractedItem { TechnicalName = "LAIT XD2S", Quantity = 2, UnitPriceCents = 109 }],
            Payments = [new ExtractedPayment { Method = "CB", AmountCents = 1250 }],
        },
    };

    private static ExtractionResult Failure(ExtractionStatus status, AiTestOutcome? transport = null, int? http = null) => new()
    {
        Status = status,
        Transport = transport,
        HttpStatus = http,
    };

    private static ScanFile Photo(string name = "ticket-1.jpg") => new(name, "image/jpeg", "AAAA");

    private static (ScanQueue Queue, InMemoryRepository<PendingScan> Repository, FakeExtractor Extractor, FakeNetwork Network, ReceiptDraftStore Drafts) Create()
    {
        var clock = new TickingClock();
        var repository = new InMemoryRepository<PendingScan>(clock);
        var extractor = new FakeExtractor();
        var network = new FakeNetwork();
        var drafts = new ReceiptDraftStore();
        return (new ScanQueue(repository, extractor, network, drafts, clock), repository, extractor, network, drafts);
    }

    [Fact]
    public async Task EnqueueAsync_keeps_the_photos_waiting()
    {
        // Arrange
        var (queue, repository, _, _, _) = Create();

        // Act
        var scan = await queue.EnqueueAsync([Photo()], null, false);

        // Assert
        scan.Status.Should().Be(PendingScanStatus.Waiting);
        (await repository.GetAsync(scan.Id))!.Files.Should().ContainSingle().Which.Base64.Should().Be("AAAA");
        (await queue.SummaryAsync()).Should().Be(new ScanQueueSummary(1, 0, 0));
    }

    [Fact]
    public async Task EnqueueAsync_refuses_a_ticket_without_files()
    {
        // Arrange
        var (queue, _, _, _, _) = Create();

        // Act
        var act = () => queue.EnqueueAsync([], null, false);

        // Assert
        await act.Should().ThrowAsync<ArgumentException>();
    }

    [Fact]
    public async Task ProcessAsync_makes_waiting_tickets_ready_and_keeps_what_was_read()
    {
        // Arrange
        var (queue, repository, extractor, _, _) = Create();
        var first = await queue.EnqueueAsync([Photo()], null, false);
        var second = await queue.EnqueueAsync([Photo(), Photo("ticket-2.jpg")], null, false);
        extractor.Results.Enqueue(Success());
        extractor.Results.Enqueue(Success());

        // Act
        var ready = await queue.ProcessAsync(includeFailed: false);

        // Assert
        ready.Should().Be(2);
        extractor.Calls.Select(call => call.Count).Should().Equal(1, 2);
        var stored = await repository.GetAsync(first.Id);
        stored!.Status.Should().Be(PendingScanStatus.Ready);
        stored.ExtractedJson.Should().Contain("Carrefour");
        stored.Model.Should().Be("m1");
        stored.Attempts.Should().Be(1);
        (await repository.GetAsync(second.Id))!.Status.Should().Be(PendingScanStatus.Ready);
    }

    [Theory]
    [InlineData(ExtractionStatus.KeyLocked, null)]
    [InlineData(ExtractionStatus.NoKey, null)]
    [InlineData(ExtractionStatus.NotConfigured, null)]
    [InlineData(ExtractionStatus.ProviderError, AiTestOutcome.Blocked)]
    [InlineData(ExtractionStatus.ProviderError, AiTestOutcome.Timeout)]
    public async Task ProcessAsync_keeps_the_ticket_waiting_with_its_cause_and_stops_when_the_environment_is_to_blame(ExtractionStatus status, AiTestOutcome? transport)
    {
        // Arrange
        var (queue, repository, extractor, _, _) = Create();
        var first = await queue.EnqueueAsync([Photo()], null, false);
        await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Failure(status, transport));

        // Act
        var ready = await queue.ProcessAsync(includeFailed: false);

        // Assert
        ready.Should().Be(0);
        extractor.Calls.Should().HaveCount(1);
        var stored = await repository.GetAsync(first.Id);
        stored!.Status.Should().Be(PendingScanStatus.Waiting);
        stored.FailureStatus.Should().Be(status.ToString());
        stored.FailureTransport.Should().Be(transport?.ToString());
    }

    [Theory]
    [InlineData(ExtractionStatus.InvalidResponse, null, null)]
    [InlineData(ExtractionStatus.ImagesNotSupported, null, null)]
    [InlineData(ExtractionStatus.ProviderError, AiTestOutcome.KeyRejected, 401)]
    [InlineData(ExtractionStatus.ProviderError, AiTestOutcome.QuotaOrRateLimit, 429)]
    public async Task ProcessAsync_marks_the_ticket_failed_with_its_cause_and_goes_on_with_the_next(ExtractionStatus status, AiTestOutcome? transport, int? http)
    {
        // Arrange
        var (queue, repository, extractor, _, _) = Create();
        var first = await queue.EnqueueAsync([Photo()], null, false);
        var second = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Failure(status, transport, http));
        extractor.Results.Enqueue(Success());

        // Act
        var ready = await queue.ProcessAsync(includeFailed: false);

        // Assert
        ready.Should().Be(1);
        var failed = await repository.GetAsync(first.Id);
        failed!.Status.Should().Be(PendingScanStatus.Failed);
        failed.FailureStatus.Should().Be(status.ToString());
        failed.FailureHttpStatus.Should().Be(http);
        (await repository.GetAsync(second.Id))!.Status.Should().Be(PendingScanStatus.Ready);
    }

    [Fact]
    public async Task ProcessAsync_leaves_failed_tickets_alone_unless_asked_and_never_rereads_a_ready_one()
    {
        // Arrange
        var (queue, repository, extractor, _, _) = Create();
        var failed = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Failure(ExtractionStatus.InvalidResponse));
        await queue.ProcessAsync(includeFailed: false);
        var ready = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Success());
        await queue.ProcessAsync(includeFailed: false);

        // Act
        var again = await queue.ProcessAsync(includeFailed: false);
        extractor.Results.Enqueue(Success());
        var retried = await queue.ProcessAsync(includeFailed: true);

        // Assert
        again.Should().Be(0);
        retried.Should().Be(1);
        extractor.Calls.Should().HaveCount(3);
        (await repository.GetAsync(failed.Id))!.Status.Should().Be(PendingScanStatus.Ready);
        (await repository.GetAsync(failed.Id))!.FailureStatus.Should().BeNull();
        (await repository.GetAsync(ready.Id))!.Attempts.Should().Be(1);
    }

    [Fact]
    public async Task ProcessOneAsync_retries_one_failed_ticket()
    {
        // Arrange
        var (queue, repository, extractor, _, _) = Create();
        var scan = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Failure(ExtractionStatus.InvalidResponse));
        await queue.ProcessAsync(includeFailed: false);
        extractor.Results.Enqueue(Success());

        // Act
        var done = await queue.ProcessOneAsync(scan.Id);

        // Assert
        done.Should().BeTrue();
        (await repository.GetAsync(scan.Id))!.Status.Should().Be(PendingScanStatus.Ready);
        (await repository.GetAsync(scan.Id))!.Attempts.Should().Be(2);
    }

    [Fact]
    public async Task StartAsync_reads_the_waiting_tickets_when_online_and_watches_the_network()
    {
        // Arrange
        var (queue, repository, extractor, network, _) = Create();
        var scan = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Success());

        // Act
        await queue.StartAsync();
        await WaitAsync(async () => (await repository.GetAsync(scan.Id))!.Status == PendingScanStatus.Ready);
        await queue.StartAsync();

        // Assert
        network.Started.Should().Be(1);
        extractor.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task The_queue_reads_nothing_while_offline_then_reads_when_the_network_returns()
    {
        // Arrange
        var (queue, repository, extractor, network, _) = Create();
        network.IsOnline = false;
        var scan = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Success());
        await queue.StartAsync();

        // Act
        await Task.Delay(50);
        var whileOffline = extractor.Calls.Count;
        network.Go(true);
        await WaitAsync(async () => (await repository.GetAsync(scan.Id))!.Status == PendingScanStatus.Ready);

        // Assert
        whileOffline.Should().Be(0);
        extractor.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task OpenDraftAsync_installs_the_draft_with_the_images_as_originals_and_the_scan_id()
    {
        // Arrange
        var (queue, _, extractor, _, drafts) = Create();
        var scan = await queue.EnqueueAsync([Photo(), Photo("ticket-2.jpg")], null, false);
        extractor.Results.Enqueue(Success());
        await queue.ProcessAsync(includeFailed: false);

        // Act
        var opened = await queue.OpenDraftAsync(scan.Id);

        // Assert
        opened.Should().BeTrue();
        var draft = drafts.Current!;
        draft.StoreName.Should().Be("Carrefour");
        draft.Amount.Should().Be(12.5m);
        draft.ScanId.Should().Be(scan.Id);
        draft.OriginalsSkipped.Should().BeFalse();
        draft.Originals!.Select(file => file.Name).Should().Equal("ticket-1.jpg", "ticket-2.jpg");
        draft.Ticket.Model.Should().Be("m1");
    }

    [Fact]
    public async Task OpenDraftAsync_keeps_the_pdf_source_as_the_only_original()
    {
        // Arrange
        var (queue, _, extractor, _, drafts) = Create();
        var pdf = new ScanFile("ticket.pdf", "application/pdf", "JVBERi0=");
        var scan = await queue.EnqueueAsync([new ScanFile("ticket.pdf", "application/pdf", "JVBERi0=")], pdf, false);
        extractor.Results.Enqueue(Success());
        await queue.ProcessAsync(includeFailed: false);

        // Act
        await queue.OpenDraftAsync(scan.Id);

        // Assert
        drafts.Current!.Originals.Should().ContainSingle().Which.Name.Should().Be("ticket.pdf");
    }

    [Fact]
    public async Task OpenDraftAsync_reports_a_skipped_original_when_the_pdf_was_too_big()
    {
        // Arrange
        var (queue, _, extractor, _, drafts) = Create();
        var scan = await queue.EnqueueAsync([Photo()], null, originalsSkipped: true);
        extractor.Results.Enqueue(Success());
        await queue.ProcessAsync(includeFailed: false);

        // Act
        await queue.OpenDraftAsync(scan.Id);

        // Assert
        drafts.Current!.OriginalsSkipped.Should().BeTrue();
        drafts.Current.Originals.Should().BeEmpty();
    }

    [Fact]
    public async Task OpenDraftAsync_refuses_a_ticket_that_is_not_ready()
    {
        // Arrange
        var (queue, _, _, _, drafts) = Create();
        var scan = await queue.EnqueueAsync([Photo()], null, false);

        // Act
        var opened = await queue.OpenDraftAsync(scan.Id);

        // Assert
        opened.Should().BeFalse();
        drafts.Current.Should().BeNull();
    }

    [Fact]
    public async Task OpenDraftAsync_sends_an_unreadable_result_back_to_failed()
    {
        // Arrange
        var (queue, repository, extractor, _, drafts) = Create();
        var scan = await queue.EnqueueAsync([Photo()], null, false);
        extractor.Results.Enqueue(Success());
        await queue.ProcessAsync(includeFailed: false);
        var stored = (await repository.GetAsync(scan.Id))!;
        stored.ExtractedJson = "{pas du json";
        await repository.UpdateAsync(stored);

        // Act
        var opened = await queue.OpenDraftAsync(scan.Id);

        // Assert
        opened.Should().BeFalse();
        drafts.Current.Should().BeNull();
        (await repository.GetAsync(scan.Id))!.Status.Should().Be(PendingScanStatus.Failed);
    }

    [Fact]
    public async Task RemoveAsync_deletes_the_entry_and_wipes_the_photos_that_a_soft_delete_would_keep()
    {
        // Arrange
        var (queue, repository, _, _, _) = Create();
        var scan = await queue.EnqueueAsync([Photo()], new ScanFile("a.pdf", "application/pdf", "JVBERi0="), false);

        // Act
        await queue.RemoveAsync(scan.Id);

        // Assert
        (await repository.GetAsync(scan.Id)).Should().BeNull();
        (await queue.ListAsync()).Should().BeEmpty();
        scan.Files.Should().BeEmpty();
        scan.PdfSource.Should().BeNull();
    }

    [Fact]
    public async Task RemoveAsync_ignores_an_unknown_entry()
    {
        // Arrange
        var (queue, _, _, _, _) = Create();

        // Act
        var act = () => queue.RemoveAsync(Guid.NewGuid());

        // Assert
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task ListAsync_returns_the_oldest_first()
    {
        // Arrange
        var (queue, _, _, _, _) = Create();
        var first = await queue.EnqueueAsync([Photo()], null, false);
        var second = await queue.EnqueueAsync([Photo()], null, false);

        // Act
        var list = await queue.ListAsync();

        // Assert
        list.Select(scan => scan.Id).Should().Equal(first.Id, second.Id);
    }

    private static async Task WaitAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(20);
        }

        throw new TimeoutException("La condition n'est jamais devenue vraie.");
    }
}
