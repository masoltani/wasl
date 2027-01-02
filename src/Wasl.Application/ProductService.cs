using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Raison du refus d'un produit (US-022).</summary>
public enum ProductError
{
    NameMissing,
    NameTooLong,
    BrandTooLong,

    /// <summary>Contenance nulle, négative ou démesurée.</summary>
    ContentInvalid,

    /// <summary>Un produit de même nom et de même marque existe déjà (la fusion de doublons viendra avec US-028).</summary>
    Duplicate,

    /// <summary>Le produit est utilisé par des achats : il ne peut être supprimé sans produit de remplacement.</summary>
    InUse,

    /// <summary>Le produit de remplacement n'existe pas, ou est le produit supprimé lui-même.</summary>
    ReplacementInvalid,
}

/// <summary>Saisie d'un produit. La contenance est en <see cref="Unit"/> ; vide si elle n'est pas connue.</summary>
public sealed record ProductInput(
    string? Name,
    string? Brand,
    ProductUnit Unit,
    decimal? Content,
    bool MealVoucherEligible,
    bool TwoYearWarranty);

public sealed record ProductResult(Product? Product, IReadOnlyList<ProductError> Errors)
{
    public bool IsSuccess => Product is not null && Errors.Count == 0;
}

/// <summary>Achats et lignes qui utilisent un produit.</summary>
public sealed record ProductUsage(int Receipts, int Lines)
{
    public bool IsUsed => Lines > 0;
}

/// <summary>Résultat d'une suppression : l'erreur éventuelle, et l'usage quand le produit est utilisé.</summary>
public sealed record ProductDeleteResult(IReadOnlyList<ProductError> Errors, ProductUsage? Usage = null)
{
    public bool IsSuccess => Errors.Count == 0;
}

/// <summary>Gestion du catalogue de produits (US-022) : créer, modifier, rechercher, supprimer.</summary>
public sealed class ProductService(IRepository<Product> products, IRepository<Receipt> receipts)
{
    public const int MaxNameLength = 150;
    public const int MaxBrandLength = 100;

    /// <summary>Contenance maximale : 1 000 000 (en grammes, 1 000 kg).</summary>
    public const decimal MaxContent = 1_000_000m;

    public Task<Product?> GetAsync(Guid id, CancellationToken cancellationToken = default) => products.GetAsync(id, cancellationToken);

    /// <summary>
    /// Produits actifs, par nom. Sans requête, tous. Avec une requête, ceux dont le nom ou la marque contient tous ses mots
    /// (casse et accents ignorés) : « lait grand » trouve « Lait GrandLait 1L ».
    /// </summary>
    public async Task<IReadOnlyList<Product>> ListAsync(string? query = null, CancellationToken cancellationToken = default)
    {
        var words = TextSearch.Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return (await products.ListAsync(cancellationToken))
            .Where(product =>
            {
                if (words.Length == 0)
                {
                    return true;
                }

                var haystack = TextSearch.Normalize($"{product.Name} {product.Brand}");
                return words.All(word => haystack.Contains(word, StringComparison.Ordinal));
            })
            .OrderBy(product => TextSearch.Normalize(product.Name), StringComparer.Ordinal)
            .ThenBy(product => product.Id)
            .ToList();
    }

    public async Task<ProductResult> CreateAsync(ProductInput input, CancellationToken cancellationToken = default)
    {
        var errors = await ValidateAsync(input, null, cancellationToken);
        if (errors.Count > 0)
        {
            return new ProductResult(null, errors);
        }

        var product = new Product();
        Apply(product, input);
        await products.AddAsync(product, cancellationToken);
        return new ProductResult(product, []);
    }

    /// <exception cref="KeyNotFoundException">Le produit n'existe pas.</exception>
    public async Task<ProductResult> UpdateAsync(Guid id, ProductInput input, CancellationToken cancellationToken = default)
    {
        var product = await products.GetAsync(id, cancellationToken)
            ?? throw new KeyNotFoundException($"Aucun produit actif ne porte l'identifiant {id}.");

        var errors = await ValidateAsync(input, id, cancellationToken);
        if (errors.Count > 0)
        {
            return new ProductResult(null, errors);
        }

        Apply(product, input);
        await products.UpdateAsync(product, cancellationToken);
        return new ProductResult(product, []);
    }

    /// <summary>Combien d'achats et de lignes d'achats actifs utilisent le produit.</summary>
    public async Task<ProductUsage> UsageAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var used = (await receipts.ListAsync(cancellationToken))
            .Select(receipt => receipt.Items.Count(item => item.ProductId == productId))
            .Where(count => count > 0)
            .ToList();
        return new ProductUsage(used.Count, used.Sum());
    }

    /// <summary>
    /// Supprime le produit (suppression logique). S'il est utilisé, la suppression est refusée (<see cref="ProductError.InUse"/>, avec l'usage)
    /// sauf si un produit de remplacement est donné : les lignes qui l'utilisent passent alors au produit de remplacement.
    /// </summary>
    public async Task<ProductDeleteResult> DeleteAsync(Guid id, Guid? replacementId = null, CancellationToken cancellationToken = default)
    {
        if (await products.GetAsync(id, cancellationToken) is null)
        {
            return new ProductDeleteResult([]);
        }

        var usage = await UsageAsync(id, cancellationToken);
        if (usage.IsUsed)
        {
            if (replacementId is null)
            {
                return new ProductDeleteResult([ProductError.InUse], usage);
            }

            if (replacementId == id || await products.GetAsync(replacementId.Value, cancellationToken) is null)
            {
                return new ProductDeleteResult([ProductError.ReplacementInvalid], usage);
            }

            foreach (var receipt in await receipts.ListAsync(cancellationToken))
            {
                if (receipt.Items.Any(item => item.ProductId == id))
                {
                    receipt.Items = receipt.Items.Select(item => item.ProductId == id ? item with { ProductId = replacementId } : item).ToList();
                    await receipts.UpdateAsync(receipt, cancellationToken);
                }
            }
        }

        await products.DeleteAsync(id, cancellationToken);
        return new ProductDeleteResult([]);
    }

    private async Task<IReadOnlyList<ProductError>> ValidateAsync(ProductInput input, Guid? ignoredId, CancellationToken cancellationToken)
    {
        var errors = new List<ProductError>();
        var name = input.Name?.Trim() ?? string.Empty;
        var brand = input.Brand?.Trim() ?? string.Empty;

        if (name.Length == 0)
        {
            errors.Add(ProductError.NameMissing);
        }
        else if (name.Length > MaxNameLength)
        {
            errors.Add(ProductError.NameTooLong);
        }

        if (brand.Length > MaxBrandLength)
        {
            errors.Add(ProductError.BrandTooLong);
        }

        if (input.Content is { } content && (content <= 0 || content > MaxContent))
        {
            errors.Add(ProductError.ContentInvalid);
        }

        if (name.Length > 0 && errors.Count == 0)
        {
            var key = (TextSearch.Normalize(name), TextSearch.Normalize(brand));
            var exists = (await products.ListAsync(cancellationToken))
                .Any(other => other.Id != ignoredId && (TextSearch.Normalize(other.Name), TextSearch.Normalize(other.Brand)) == key);
            if (exists)
            {
                errors.Add(ProductError.Duplicate);
            }
        }

        return errors;
    }

    private static void Apply(Product product, ProductInput input)
    {
        product.Name = input.Name!.Trim();
        product.Brand = string.IsNullOrWhiteSpace(input.Brand) ? null : input.Brand.Trim();
        product.Unit = input.Unit;
        product.Content = input.Content;
        product.MealVoucherEligible = input.MealVoucherEligible;
        product.TwoYearWarranty = input.TwoYearWarranty;
    }
}
