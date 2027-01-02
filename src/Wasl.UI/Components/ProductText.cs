using Microsoft.Extensions.Localization;
using Wasl.Domain;
using Wasl.UI.Resources;

namespace Wasl.UI.Components;

/// <summary>Textes du catalogue : unité, contenance et messages d'erreur (US-022).</summary>
public static class ProductText
{
    public static string Unit(IStringLocalizer<Strings> L, ProductUnit unit) => unit switch
    {
        ProductUnit.Kilogram => L["Unit_Kilogram"].Value,
        ProductUnit.Gram => L["Unit_Gram"].Value,
        ProductUnit.Litre => L["Unit_Litre"].Value,
        ProductUnit.Centilitre => L["Unit_Centilitre"].Value,
        ProductUnit.Millilitre => L["Unit_Millilitre"].Value,
        _ => L["Unit_Piece"].Value,
    };

    /// <summary>« 1 L », « 6 pièce(s) » ; vide si la contenance n'est pas connue.</summary>
    public static string Content(IStringLocalizer<Strings> L, Product product) =>
        product.Content is { } content ? $"{Money.FormatQuantity(content)} {Unit(L, product.Unit)}" : string.Empty;

    /// <summary>Deuxième ligne d'un produit : marque, contenance et mentions, séparées par des points médians.</summary>
    public static string Summary(IStringLocalizer<Strings> L, Product product)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(product.Brand))
        {
            parts.Add(product.Brand);
        }

        if (product.Content is not null)
        {
            parts.Add(Content(L, product));
        }

        if (product.MealVoucherEligible)
        {
            parts.Add(L["Detail_Item_MealVoucher"].Value);
        }

        if (product.TwoYearWarranty)
        {
            parts.Add(L["Detail_Item_Warranty"].Value);
        }

        return string.Join(" · ", parts);
    }

    public static string Error(IStringLocalizer<Strings> L, Wasl.Application.ProductError error) => error switch
    {
        Wasl.Application.ProductError.NameMissing => L["Product_Error_NameMissing"].Value,
        Wasl.Application.ProductError.NameTooLong => L["Product_Error_NameTooLong"].Value,
        Wasl.Application.ProductError.BrandTooLong => L["Product_Error_BrandTooLong"].Value,
        Wasl.Application.ProductError.ContentInvalid => L["Product_Error_ContentInvalid"].Value,
        Wasl.Application.ProductError.Duplicate => L["Product_Error_Duplicate"].Value,
        Wasl.Application.ProductError.InUse => L["Product_Error_InUse"].Value,
        _ => L["Product_Error_ReplacementInvalid"].Value,
    };
}
