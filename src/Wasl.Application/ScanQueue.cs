using System.Text.Json;
using Wasl.Domain;

namespace Wasl.Application;

/// <summary>Nombre d'entrées de la file, par état.</summary>
public sealed record ScanQueueSummary(int Waiting, int Failed, int Ready)
{
    public int Total => Waiting + Failed + Ready;
}

/// <summary>
/// File des tickets « à extraire » (US-021) : une photo prise sans réseau n'est pas perdue, elle est lue plus tard par l'IA.
/// La lecture démarre au retour du réseau, au lancement de l'application, ou sur demande. Une lecture qui échoue garde sa cause.
/// </summary>
public sealed class ScanQueue(
    IRepository<PendingScan> scans,
    IReceiptExtractor extractor,
    INetworkStatus network,
    ReceiptDraftStore drafts,
    TimeProvider clock)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private bool _started;

    /// <summary>Déclenché quand la file change (entrée ajoutée, lue, retirée).</summary>
    public event Action? Changed;

    /// <summary>Vrai pendant qu'une lecture est en cours.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>Range un ticket dans la file. Il sera lu au retour du réseau ou sur demande.</summary>
    /// <param name="files">Fichiers à envoyer à l'IA (images réduites, ou un PDF tel quel, ou ses pages rendues), dans l'ordre.</param>
    /// <param name="pdfSource">PDF d'origine à conserver comme preuve d'achat, s'il y en a un et qu'il n'est pas trop lourd.</param>
    /// <param name="originalsSkipped">Le PDF d'origine est trop lourd pour être conservé.</param>
    /// <exception cref="ArgumentException">Aucun fichier.</exception>
    public async Task<PendingScan> EnqueueAsync(
        IReadOnlyList<ScanFile> files, ScanFile? pdfSource, bool originalsSkipped, CancellationToken cancellationToken = default)
    {
        if (files.Count == 0)
        {
            throw new ArgumentException("Un ticket sans fichier ne peut pas être mis en file.", nameof(files));
        }

        var scan = new PendingScan { Files = [.. files], PdfSource = pdfSource, OriginalsSkipped = originalsSkipped };
        await scans.AddAsync(scan, cancellationToken);
        Changed?.Invoke();
        return scan;
    }

    /// <summary>Toutes les entrées, de la plus ancienne à la plus récente.</summary>
    public async Task<IReadOnlyList<PendingScan>> ListAsync(CancellationToken cancellationToken = default) =>
        (await scans.ListAsync(cancellationToken)).OrderBy(scan => scan.CreatedAt).ThenBy(scan => scan.Id).ToList();

    public async Task<ScanQueueSummary> SummaryAsync(CancellationToken cancellationToken = default)
    {
        var all = await scans.ListAsync(cancellationToken);
        return new ScanQueueSummary(
            all.Count(scan => scan.Status == PendingScanStatus.Waiting),
            all.Count(scan => scan.Status == PendingScanStatus.Failed),
            all.Count(scan => scan.Status == PendingScanStatus.Ready));
    }

    /// <summary>
    /// Surveille le réseau : la file se vide toute seule au retour de la connexion, et une fois au lancement si l'appareil est en ligne.
    /// Sans effet si déjà fait. Ne lève jamais d'exception (le stockage peut être indisponible).
    /// </summary>
    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_started)
        {
            return;
        }

        _started = true;
        await network.StartAsync(cancellationToken);
        network.Changed += OnNetworkChanged;
        if (network.IsOnline)
        {
            _ = RunQuietlyAsync();
        }
    }

    private void OnNetworkChanged()
    {
        if (network.IsOnline)
        {
            _ = RunQuietlyAsync();
        }
    }

    private async Task RunQuietlyAsync()
    {
        try
        {
            await ProcessAsync(includeFailed: false);
        }
        catch (Exception exception) when (exception is StorageUnavailableException or InvalidOperationException or KeyNotFoundException)
        {
            // Stockage indisponible ou entrée retirée entre-temps : rien à faire en tâche de fond, la file se relira à la demande.
        }
    }

    /// <summary>
    /// Lit les tickets en attente, l'un après l'autre (ceux en échec aussi si <paramref name="includeFailed"/>). S'arrête dès qu'un échec
    /// vient de l'environnement (pas de réseau, clé verrouillée, IA non configurée) : les suivants échoueraient de la même façon.
    /// Sans effet si une lecture est déjà en cours. Renvoie le nombre de brouillons devenus prêts.
    /// </summary>
    public async Task<int> ProcessAsync(bool includeFailed, CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return 0;
        }

        IsRunning = true;
        Changed?.Invoke();
        var ready = 0;
        try
        {
            foreach (var scan in await ListAsync(cancellationToken))
            {
                if (scan.Status == PendingScanStatus.Ready || (scan.Status == PendingScanStatus.Failed && !includeFailed))
                {
                    continue;
                }

                var outcome = await ExtractAsync(scan, cancellationToken);
                if (outcome == ScanOutcome.Ready)
                {
                    ready++;
                }
                else if (outcome == ScanOutcome.Stopped)
                {
                    break;
                }
            }
        }
        finally
        {
            IsRunning = false;
            _gate.Release();
            Changed?.Invoke();
        }

        return ready;
    }

    /// <summary>Lit un seul ticket, même s'il est en échec (« Réessayer »). Sans effet s'il est déjà prêt, ou si une lecture est en cours.</summary>
    public async Task<bool> ProcessOneAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!await _gate.WaitAsync(0, cancellationToken))
        {
            return false;
        }

        IsRunning = true;
        Changed?.Invoke();
        try
        {
            var scan = await scans.GetAsync(id, cancellationToken);
            return scan is not null && scan.Status != PendingScanStatus.Ready && await ExtractAsync(scan, cancellationToken) == ScanOutcome.Ready;
        }
        finally
        {
            IsRunning = false;
            _gate.Release();
            Changed?.Invoke();
        }
    }

    private enum ScanOutcome
    {
        Ready,
        Failed,

        /// <summary>Échec dû à l'environnement : inutile d'essayer les autres maintenant.</summary>
        Stopped,
    }

    private async Task<ScanOutcome> ExtractAsync(PendingScan scan, CancellationToken cancellationToken)
    {
        var images = scan.Files.Select(file => new ExtractionImage(file.Base64, file.MimeType)).ToList();
        var result = await extractor.ExtractAsync(images, cancellationToken);

        scan.Attempts++;
        scan.LastAttemptAt = clock.GetUtcNow();
        scan.Model = result.Model;
        scan.PromptVersion = result.PromptVersion;

        if (result.IsSuccess && result.Receipt is { } receipt)
        {
            scan.Status = PendingScanStatus.Ready;
            scan.ExtractedJson = JsonSerializer.Serialize(receipt);
            scan.FailureStatus = null;
            scan.FailureTransport = null;
            scan.FailureHttpStatus = null;
            scan.FailureDetail = null;
            await scans.UpdateAsync(scan, cancellationToken);
            Changed?.Invoke();
            return ScanOutcome.Ready;
        }

        var environment = IsEnvironmentFailure(result);
        scan.Status = environment ? PendingScanStatus.Waiting : PendingScanStatus.Failed;
        scan.FailureStatus = result.Status.ToString();
        scan.FailureTransport = result.Transport?.ToString();
        scan.FailureHttpStatus = result.HttpStatus;
        scan.FailureDetail = result.Problems.Count > 0 ? string.Join(" ", result.Problems) : null;
        await scans.UpdateAsync(scan, cancellationToken);
        Changed?.Invoke();
        return environment ? ScanOutcome.Stopped : ScanOutcome.Failed;
    }

    /// <summary>
    /// Échec qui ne dit rien du ticket et qui passera de lui-même ou après un geste de l'utilisateur : pas de réseau ou fournisseur injoignable,
    /// clé verrouillée ou absente, IA non configurée. Le ticket reste « en attente » ; les autres échecs le marquent « en échec ».
    /// </summary>
    internal static bool IsEnvironmentFailure(ExtractionResult result) => result.Status switch
    {
        ExtractionStatus.KeyLocked or ExtractionStatus.NoKey or ExtractionStatus.NotConfigured => true,
        ExtractionStatus.ProviderError => result.Transport is AiTestOutcome.Blocked or AiTestOutcome.Timeout,
        _ => false,
    };

    /// <summary>
    /// Prépare le brouillon d'un ticket lu et l'installe comme brouillon en cours. Faux si l'entrée n'existe plus, n'est pas prête,
    /// ou si ce qui a été lu est illisible (l'entrée repasse alors en échec, pour pouvoir être relue).
    /// </summary>
    public async Task<bool> OpenDraftAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var scan = await scans.GetAsync(id, cancellationToken);
        if (scan is null || scan.Status != PendingScanStatus.Ready || scan.ExtractedJson is null)
        {
            return false;
        }

        ExtractedReceipt? extracted;
        try
        {
            extracted = JsonSerializer.Deserialize<ExtractedReceipt>(scan.ExtractedJson);
        }
        catch (JsonException)
        {
            extracted = null;
        }

        if (extracted is null)
        {
            scan.Status = PendingScanStatus.Failed;
            scan.ExtractedJson = null;
            scan.FailureStatus = ExtractionStatus.InvalidResponse.ToString();
            scan.FailureTransport = null;
            scan.FailureHttpStatus = null;
            scan.FailureDetail = null;
            await scans.UpdateAsync(scan, cancellationToken);
            Changed?.Invoke();
            return false;
        }

        drafts.Set(ReceiptDraft.From(extracted, scan.Model, scan.PromptVersion, clock) with
        {
            Originals = OriginalsOf(scan),
            OriginalsSkipped = scan.OriginalsSkipped && scan.PdfSource is null,
            ScanId = scan.Id,
        });
        return true;
    }

    /// <summary>Fichiers à conserver comme preuve d'achat : le PDF d'origine, ou les images telles qu'envoyées (déjà réduites).</summary>
    internal static IReadOnlyList<OriginalFile> OriginalsOf(PendingScan scan)
    {
        if (scan.PdfSource is { } pdf)
        {
            return [new OriginalFile(pdf.Name, pdf.MimeType, pdf.Base64)];
        }

        if (scan.OriginalsSkipped)
        {
            return [];
        }

        return scan.Files.Select((file, index) => new OriginalFile($"ticket-{index + 1}.jpg", file.MimeType, file.Base64)).ToList();
    }

    /// <summary>
    /// Retire l'entrée de la file (ticket enregistré, ou supprimé par l'utilisateur) et efface ses fichiers : la suppression étant logique,
    /// les photos resteraient sinon sur l'appareil. Sans effet si l'entrée n'existe plus.
    /// </summary>
    public async Task RemoveAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var scan = await scans.GetAsync(id, cancellationToken);
        if (scan is null)
        {
            return;
        }

        scan.Files = [];
        scan.PdfSource = null;
        scan.ExtractedJson = null;
        await scans.UpdateAsync(scan, cancellationToken);
        await scans.DeleteAsync(id, cancellationToken);
        Changed?.Invoke();
    }
}
