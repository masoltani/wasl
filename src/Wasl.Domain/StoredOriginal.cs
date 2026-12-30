namespace Wasl.Domain;

/// <summary>
/// Référence, dans l'achat, à un original conservé (photo ou PDF du ticket, US-019). Le contenu est rangé à part, sous le même
/// identifiant : l'achat reste léger à charger et à lister.
/// </summary>
/// <param name="Id">Identifiant du contenu.</param>
/// <param name="Name">Nom du fichier, pour l'affichage.</param>
/// <param name="MimeType">Type du fichier (image/jpeg, application/pdf).</param>
/// <param name="SizeBytes">Taille du fichier en octets, pour l'indicateur d'espace utilisé.</param>
public sealed record StoredOriginal(Guid Id, string Name, string MimeType, long SizeBytes);
