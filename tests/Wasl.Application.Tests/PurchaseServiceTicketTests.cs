using AwesomeAssertions;
using Wasl.Client.Core.Storage;
using Wasl.Domain;

namespace Wasl.Application.Tests;

public class PurchaseServiceTicketTests
{
    private static readonly FixedClock Clock = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));
    private static readonly DateTime Local = new(2026, 12, 26, 11, 30, 0);

    private static (PurchaseService Service, InMemoryRepository<Receipt> Repository) CreateSut()
    {
        var repository = new InMemoryRepository<Receipt>(Clock);
        return (new PurchaseService(repository, Clock), repository);
    }

    private static TicketInput Ticket(decimal? tax = 1.70m) =>
        new(" 1 rue X ", "Lyon", 13.00m, tax, 0.50m, 3.20m, "modele", "1");

    private static RecordPurchaseCommand Command(
        string store = "Carrefour", decimal amount = 14.70m, DateTime? local = null, TicketInput? ticket = null, bool check = false) =>
        new(store, local ?? Local, amount, [], null, ticket, check);

    [Fact]
    public async Task RecordAsync_with_ticket_details_saves_a_scanned_receipt()
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(ticket: Ticket()));

        // Assert
        result.Succeeded.Should().BeTrue();
        var saved = (await repository.ListAsync()).Single();
        saved.Source.Should().Be(ReceiptSource.Scanned);
        saved.Ticket.Should().NotBeNull();
        saved.Ticket!.Address.Should().Be("1 rue X");
        saved.Ticket.City.Should().Be("Lyon");
        saved.Ticket.TotalExcludingTaxCents.Should().Be(1300);
        saved.Ticket.TaxCents.Should().Be(170);
        saved.Ticket.TotalDiscountCents.Should().Be(50);
        saved.Ticket.LoyaltyBalanceCents.Should().Be(320);
        saved.Ticket.Model.Should().Be("modele");
        saved.Ticket.PromptVersion.Should().Be("1");
    }

    [Fact]
    public async Task RecordAsync_without_ticket_stays_manual()
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        await service.RecordAsync(Command());

        // Assert
        var saved = (await repository.ListAsync()).Single();
        saved.Source.Should().Be(ReceiptSource.Manual);
        saved.Ticket.Should().BeNull();
    }

    [Fact]
    public async Task RecordAsync_refuses_a_negative_ticket_amount()
    {
        // Arrange
        var (service, repository) = CreateSut();

        // Act
        var result = await service.RecordAsync(Command(ticket: Ticket(tax: -1m)));

        // Assert
        result.Errors.Should().Contain(ReceiptError.TicketAmountInvalid);
        (await repository.ListAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateAsync_without_ticket_keeps_the_ticket_and_the_source()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var id = (await service.RecordAsync(Command(ticket: Ticket()))).Receipt!.Id;

        // Act
        await service.UpdateAsync(id, Command(amount: 15m));

        // Assert
        var saved = (await repository.ListAsync()).Single();
        saved.TotalCents.Should().Be(1500);
        saved.Source.Should().Be(ReceiptSource.Scanned);
        saved.Ticket!.City.Should().Be("Lyon");
    }

    [Fact]
    public async Task UpdateAsync_with_ticket_replaces_the_details()
    {
        // Arrange
        var (service, repository) = CreateSut();
        var id = (await service.RecordAsync(Command(ticket: Ticket()))).Receipt!.Id;

        // Act
        await service.UpdateAsync(id, Command(ticket: new TicketInput(null, "Paris", null, null, null, null, null, null)));

        // Assert
        (await repository.ListAsync()).Single().Ticket!.City.Should().Be("Paris");
    }

    [Fact]
    public async Task RecordAsync_flags_a_duplicate_ignoring_case_and_accents()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await service.RecordAsync(Command(store: "Intermarché"));

        // Act
        var result = await service.RecordAsync(Command(store: "INTERMARCHE", check: true));

        // Assert
        result.Succeeded.Should().BeFalse();
        result.Errors.Should().Equal(ReceiptError.PossibleDuplicate);
        (await repository.ListAsync()).Should().HaveCount(1);
    }

    [Fact]
    public async Task RecordAsync_keeps_the_duplicate_when_the_check_is_off()
    {
        // Arrange
        var (service, repository) = CreateSut();
        await service.RecordAsync(Command());

        // Act
        var result = await service.RecordAsync(Command(check: false));

        // Assert
        result.Succeeded.Should().BeTrue();
        (await repository.ListAsync()).Should().HaveCount(2);
    }

    [Fact]
    public async Task RecordAsync_does_not_flag_a_different_total()
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(Command());

        // Act
        var result = await service.RecordAsync(Command(amount: 14.71m, check: true));

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public async Task RecordAsync_flags_a_time_read_one_minute_off(int minutes)
    {
        // Arrange
        var (service, repository) = CreateSut();
        await service.RecordAsync(Command());

        // Act
        var result = await service.RecordAsync(Command(local: Local.AddMinutes(minutes), check: true));

        // Assert
        result.Errors.Should().Equal(ReceiptError.PossibleDuplicate);
        (await repository.ListAsync()).Should().HaveCount(1);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(2)]
    [InlineData(60)]
    public async Task RecordAsync_does_not_flag_a_time_more_than_one_minute_away(int minutes)
    {
        // Arrange
        var (service, _) = CreateSut();
        await service.RecordAsync(Command());

        // Act
        var result = await service.RecordAsync(Command(local: Local.AddMinutes(minutes), check: true));

        // Assert
        result.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task RecordAsync_returns_the_existing_receipt_with_the_warning()
    {
        // Arrange
        var (service, _) = CreateSut();
        var first = (await service.RecordAsync(Command())).Receipt!;

        // Act
        var result = await service.RecordAsync(Command(check: true));

        // Assert
        result.Duplicate!.Id.Should().Be(first.Id);
    }

    [Fact]
    public async Task FindDuplicateAsync_prefers_the_closest_in_time()
    {
        // Arrange
        var (service, _) = CreateSut();
        var before = (await service.RecordAsync(Command(local: Local.AddMinutes(-1)))).Receipt!;
        var exact = (await service.RecordAsync(Command())).Receipt!;
        var candidate = new Receipt { StoreName = "Carrefour", PurchasedAt = exact.PurchasedAt.AddSeconds(20), TotalCents = exact.TotalCents };

        // Act
        var found = await service.FindDuplicateAsync(candidate);

        // Assert
        found!.Id.Should().Be(exact.Id);
        found.Id.Should().NotBe(before.Id);
    }

    [Fact]
    public async Task RecordAsync_ignores_a_deleted_receipt_when_looking_for_a_duplicate()
    {
        // Arrange
        var (service, _) = CreateSut();
        var first = (await service.RecordAsync(Command())).Receipt!;
        await service.DeleteAsync(first.Id);

        // Act
        var result = await service.RecordAsync(Command(check: true));

        // Assert
        result.Succeeded.Should().BeTrue();
    }
}
