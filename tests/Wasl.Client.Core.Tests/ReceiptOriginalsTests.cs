using System.Text.Json;
using AwesomeAssertions;
using Wasl.Application;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Client.Core.Tests;

public class ReceiptOriginalsTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);

    private sealed record Sut(ReceiptOriginals Service, InMemoryRepository<Receipt> Receipts, InMemoryDocumentStore Store, TestClock Clock);

    private static Sut CreateSut()
    {
        var store = new InMemoryDocumentStore();
        var clock = new TestClock(Start);
        var receipts = new InMemoryRepository<Receipt>(clock);
        return new Sut(new ReceiptOriginals(store, receipts, clock), receipts, store, clock);
    }

    private static async Task<Receipt> AddReceiptAsync(Sut sut)
    {
        var receipt = new Receipt { StoreName = "Carrefour", PurchasedAt = Start, TotalCents = 1000 };
        await sut.Receipts.AddAsync(receipt);
        return receipt;
    }

    // « QUJD » = 3 octets, « QUJDRA== » = 4 octets.
    private static OriginalFile Jpeg(string name = "ticket.jpg", string data = "QUJD") => new(name, "image/jpeg", data);

    [Fact]
    public async Task AttachAsync_stores_the_content_and_links_it_to_the_receipt()
    {
        // Arrange
        var sut = CreateSut();
        var receipt = await AddReceiptAsync(sut);

        // Act
        var added = await sut.Service.AttachAsync(receipt.Id, [Jpeg(), new OriginalFile("ticket.pdf", "application/pdf", "QUJDRA==")]);

        // Assert
        added.Select(original => (original.Name, original.SizeBytes)).Should().Equal(("ticket.jpg", 3L), ("ticket.pdf", 4L));
        var saved = (await sut.Receipts.GetAsync(receipt.Id))!;
        saved.Originals.Should().Equal(added);
        var content = await sut.Service.GetAsync(added[0].Id);
        content.Should().Be(new OriginalContent("ticket.jpg", "image/jpeg", "QUJD"));
        sut.Store.Documents("receiptOriginals").Should().HaveCount(2);
    }

    [Fact]
    public async Task AttachAsync_keeps_the_originals_already_attached()
    {
        // Arrange
        var sut = CreateSut();
        var receipt = await AddReceiptAsync(sut);
        await sut.Service.AttachAsync(receipt.Id, [Jpeg("a.jpg")]);

        // Act
        await sut.Service.AttachAsync(receipt.Id, [Jpeg("b.jpg")]);

        // Assert
        (await sut.Receipts.GetAsync(receipt.Id))!.Originals.Select(original => original.Name).Should().Equal("a.jpg", "b.jpg");
    }

    [Fact]
    public async Task AttachAsync_refuses_more_than_the_size_allowed_per_receipt()
    {
        // Arrange
        var sut = CreateSut();
        var receipt = await AddReceiptAsync(sut);
        var huge = new OriginalFile("gros.pdf", "application/pdf", new string('A', (int)(OriginalLimits.MaxBytesPerReceipt / 3 * 4) + 8));

        // Act
        var act = () => sut.Service.AttachAsync(receipt.Id, [huge]);

        // Assert
        await act.Should().ThrowAsync<InvalidOperationException>();
        sut.Store.Documents("receiptOriginals").Should().BeEmpty();
    }

    [Fact]
    public async Task AttachAsync_refuses_an_unknown_receipt_and_an_empty_file()
    {
        // Arrange
        var sut = CreateSut();
        var receipt = await AddReceiptAsync(sut);

        // Act
        var unknown = () => sut.Service.AttachAsync(Guid.NewGuid(), [Jpeg()]);
        var empty = () => sut.Service.AttachAsync(receipt.Id, [new OriginalFile("vide.jpg", "image/jpeg", string.Empty)]);

        // Assert
        await unknown.Should().ThrowAsync<KeyNotFoundException>();
        await empty.Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task GetAsync_returns_null_for_an_unknown_original()
    {
        // Arrange
        var sut = CreateSut();

        // Act
        var content = await sut.Service.GetAsync(Guid.NewGuid());

        // Assert
        content.Should().BeNull();
    }

    [Fact]
    public async Task MarkDeletedAsync_hides_the_content_and_RestoreAsync_brings_it_back()
    {
        // Arrange
        var sut = CreateSut();
        var receipt = await AddReceiptAsync(sut);
        await sut.Service.AttachAsync(receipt.Id, [Jpeg()]);
        var saved = (await sut.Receipts.GetAsync(receipt.Id))!;

        // Act
        await sut.Service.MarkDeletedAsync(saved);
        var whileDeleted = await sut.Service.GetAsync(saved.Originals[0].Id);
        await sut.Service.RestoreAsync(saved);
        var afterRestore = await sut.Service.GetAsync(saved.Originals[0].Id);

        // Assert
        whileDeleted.Should().BeNull();
        afterRestore.Should().NotBeNull();
    }

    [Fact]
    public async Task PurgeDeletedAsync_erases_the_content_only_after_the_grace_period()
    {
        // Arrange
        var sut = CreateSut();
        var receipt = await AddReceiptAsync(sut);
        await sut.Service.AttachAsync(receipt.Id, [Jpeg()]);
        var saved = (await sut.Receipts.GetAsync(receipt.Id))!;
        await sut.Service.MarkDeletedAsync(saved);

        // Act
        var tooEarly = await sut.Service.PurgeDeletedAsync();
        sut.Clock.Advance(OriginalLimits.DeletionGrace + TimeSpan.FromMinutes(1));
        var purged = await sut.Service.PurgeDeletedAsync();
        var again = await sut.Service.PurgeDeletedAsync();
        await sut.Service.RestoreAsync(saved);

        // Assert
        tooEarly.Should().Be(0);
        purged.Should().Be(1);
        again.Should().Be(0);
        var stored = JsonDocument.Parse(sut.Store.Documents("receiptOriginals")[saved.Originals[0].Id.ToString()]).RootElement;
        stored.GetProperty("data").GetString().Should().BeEmpty();
        (await sut.Service.GetAsync(saved.Originals[0].Id)).Should().BeNull();
    }

    [Fact]
    public async Task GetUsageAsync_counts_the_originals_of_active_receipts_only()
    {
        // Arrange
        var sut = CreateSut();
        var kept = await AddReceiptAsync(sut);
        var removed = await AddReceiptAsync(sut);
        await sut.Service.AttachAsync(kept.Id, [Jpeg(), Jpeg("b.jpg", "QUJDRA==")]);
        await sut.Service.AttachAsync(removed.Id, [Jpeg()]);
        await sut.Receipts.DeleteAsync(removed.Id);

        // Act
        var usage = await sut.Service.GetUsageAsync();

        // Assert
        usage.Should().Be(new OriginalsUsage(2, 7));
    }

    [Fact]
    public void OriginalFile_computes_its_real_size_from_the_base64_text()
    {
        // Arrange / Act / Assert
        new OriginalFile("a", "x", "QUJD").SizeBytes.Should().Be(3);
        new OriginalFile("a", "x", "QUJDRA==").SizeBytes.Should().Be(4);
        new OriginalFile("a", "x", "QUJDREU=").SizeBytes.Should().Be(5);
        new OriginalFile("a", "x", string.Empty).SizeBytes.Should().Be(0);
    }
}
