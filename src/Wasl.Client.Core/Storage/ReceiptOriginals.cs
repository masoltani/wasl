using System.Text.Json;
using Wasl.Application;
using Wasl.Domain;

namespace Wasl.Client.Core.Storage;

/// <summary>
/// Conservation locale des originaux (US-019), dans la collection <see cref="CollectionName"/>. Un document par fichier, avec les mêmes
/// clés <c>id</c> et <c>updatedAt</c> que les autres, pour que la sauvegarde sache les fusionner. Les achats ne portent que les références
/// (<see cref="StoredOriginal"/>). Le magasin de documents ne sait pas supprimer : effacer un original remplace son contenu par un texte
/// vide en gardant sa trace (<c>deletedAt</c>), ce qui libère l'espace.
/// </summary>
public sealed class ReceiptOriginals(IDocumentStore store, IRepository<Receipt> receipts, TimeProvider timeProvider) : IReceiptOriginals
{
    public const string CollectionName = "receiptOriginals";

    internal sealed class Document
    {
        public Guid Id { get; set; }

        public DateTimeOffset CreatedAt { get; set; }

        public DateTimeOffset UpdatedAt { get; set; }

        public DateTimeOffset? DeletedAt { get; set; }

        public Guid ReceiptId { get; set; }

        public string Name { get; set; } = string.Empty;

        public string MimeType { get; set; } = string.Empty;

        public long SizeBytes { get; set; }

        /// <summary>Contenu en base 64 ; vide une fois l'original effacé.</summary>
        public string Data { get; set; } = string.Empty;
    }

    public async Task<IReadOnlyList<StoredOriginal>> AttachAsync(Guid receiptId, IReadOnlyList<OriginalFile> files, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Count == 0)
        {
            return [];
        }

        if (files.Any(file => file.SizeBytes <= 0))
        {
            throw new InvalidOperationException("Un original est vide.");
        }

        var receipt = await receipts.GetAsync(receiptId, cancellationToken)
            ?? throw new KeyNotFoundException($"Aucun achat actif ne porte l'identifiant {receiptId}.");
        if (receipt.Originals.Sum(original => original.SizeBytes) + files.Sum(file => file.SizeBytes) > OriginalLimits.MaxBytesPerReceipt)
        {
            throw new InvalidOperationException("Les originaux de cet achat dépassent la taille permise.");
        }

        var now = timeProvider.GetUtcNow();
        var added = new List<StoredOriginal>();
        foreach (var file in files)
        {
            var document = new Document
            {
                Id = Guid.CreateVersion7(),
                CreatedAt = now,
                UpdatedAt = now,
                ReceiptId = receiptId,
                Name = file.Name,
                MimeType = file.MimeType,
                SizeBytes = file.SizeBytes,
                Data = file.Base64,
            };
            await store.PutAsync(CollectionName, Serialize(document), cancellationToken);
            added.Add(new StoredOriginal(document.Id, document.Name, document.MimeType, document.SizeBytes));
        }

        receipt.Originals.AddRange(added);
        await receipts.UpdateAsync(receipt, cancellationToken);
        return added;
    }

    public async Task<OriginalContent?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var document = await ReadAsync(id, cancellationToken);
        return document is { DeletedAt: null } && document.Data.Length > 0
            ? new OriginalContent(document.Name, document.MimeType, document.Data)
            : null;
    }

    public async Task MarkDeletedAsync(Receipt receipt, CancellationToken cancellationToken = default)
    {
        foreach (var original in receipt.Originals)
        {
            var document = await ReadAsync(original.Id, cancellationToken);
            if (document is { DeletedAt: null })
            {
                var now = timeProvider.GetUtcNow();
                document.DeletedAt = now;
                document.UpdatedAt = now;
                await store.PutAsync(CollectionName, Serialize(document), cancellationToken);
            }
        }
    }

    public async Task RestoreAsync(Receipt receipt, CancellationToken cancellationToken = default)
    {
        foreach (var original in receipt.Originals)
        {
            var document = await ReadAsync(original.Id, cancellationToken);
            if (document is { DeletedAt: not null } && document.Data.Length > 0)
            {
                document.DeletedAt = null;
                document.UpdatedAt = timeProvider.GetUtcNow();
                await store.PutAsync(CollectionName, Serialize(document), cancellationToken);
            }
        }
    }

    public async Task<int> PurgeDeletedAsync(CancellationToken cancellationToken = default)
    {
        var limit = timeProvider.GetUtcNow() - OriginalLimits.DeletionGrace;
        var purged = 0;
        foreach (var json in await store.ListAsync(CollectionName, cancellationToken))
        {
            var document = Deserialize(json);
            if (document.DeletedAt is { } deletedAt && deletedAt <= limit && document.Data.Length > 0)
            {
                document.Data = string.Empty;
                document.UpdatedAt = timeProvider.GetUtcNow();
                await store.PutAsync(CollectionName, Serialize(document), cancellationToken);
                purged++;
            }
        }

        return purged;
    }

    public async Task<OriginalsUsage> GetUsageAsync(CancellationToken cancellationToken = default)
    {
        var all = (await receipts.ListAsync(cancellationToken)).SelectMany(receipt => receipt.Originals).ToList();
        return new OriginalsUsage(all.Count, all.Sum(original => original.SizeBytes));
    }

    private async Task<Document?> ReadAsync(Guid id, CancellationToken cancellationToken)
    {
        var json = await store.GetAsync(CollectionName, id.ToString(), cancellationToken);
        return json is null ? null : Deserialize(json);
    }

    private static string Serialize(Document document) => JsonSerializer.Serialize(document, StorageJson.Options);

    private static Document Deserialize(string json) =>
        JsonSerializer.Deserialize<Document>(json, StorageJson.Options)
        ?? throw new InvalidOperationException("Document stocké illisible.");
}
