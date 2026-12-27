using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Dépenses d'une enseigne sur un mois. <see cref="Percent"/> est la part du total du mois, arrondie à l'entier.</summary>
public sealed record StoreSpending(string StoreName, long TotalCents, int PurchaseCount, int Percent);

/// <summary>Dépenses d'un mois civil (à l'heure de l'appareil).</summary>
public sealed record MonthSummary(int Year, int Month, long TotalCents, int PurchaseCount, IReadOnlyList<StoreSpending> Stores)
{
    public bool IsEmpty => PurchaseCount == 0;
}

/// <summary>Totaux de dépenses (US-008).</summary>
public sealed class SpendingService(IRepository<Receipt> receipts, TimeProvider timeProvider)
{
    /// <summary>
    /// Total et répartition par enseigne des achats d'un mois civil. Tous les achats actifs comptent, avec ou sans ticket.
    /// Les enseignes sont regroupées sans tenir compte de la casse, de la plus dépensée à la moins dépensée.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">Mois ou année hors limites.</exception>
    public async Task<MonthSummary> GetMonthAsync(int year, int month, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(month, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(month, 12);
        ArgumentOutOfRangeException.ThrowIfLessThan(year, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(year, 9998);

        var zone = timeProvider.LocalTimeZone;
        var first = new DateTime(year, month, 1);
        var start = LocalTime.ToUtc(first, zone);
        var end = LocalTime.ToUtc(first.AddMonths(1), zone);

        var inMonth = (await receipts.ListAsync(cancellationToken))
            .Where(receipt => receipt.PurchasedAt >= start && receipt.PurchasedAt < end)
            .ToList();

        var total = inMonth.Sum(receipt => receipt.TotalCents);

        var stores = inMonth
            .GroupBy(receipt => receipt.StoreName, StringComparer.OrdinalIgnoreCase)
            .Select(group => new
            {
                Name = group.OrderByDescending(receipt => receipt.PurchasedAt).First().StoreName,
                Total = group.Sum(receipt => receipt.TotalCents),
                Count = group.Count(),
            })
            .OrderByDescending(store => store.Total)
            .ThenBy(store => store.Name, StringComparer.Ordinal)
            .Select(store => new StoreSpending(
                store.Name,
                store.Total,
                store.Count,
                total > 0 ? (int)Math.Round(100m * store.Total / total, MidpointRounding.AwayFromZero) : 0))
            .ToList();

        return new MonthSummary(year, month, total, inMonth.Count, stores);
    }
}
