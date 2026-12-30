using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Wasl.Application;
using Wasl.Client.Core.Storage;
using Wasl.Domain;
using Wasl.ExtractionBenchmark;

// Mesure de la qualité d'extraction (US-013).
//   dotnet run --project tools/Wasl.ExtractionBenchmark -- <configuration.json> [--brouillons]
// Voir docs/mesure-extraction.md.

var arguments = args.ToList();
var draftsOnly = arguments.Remove("--brouillons");
if (arguments.Count != 1)
{
    Console.Error.WriteLine("Usage : Wasl.ExtractionBenchmark <configuration.json> [--brouillons]");
    return 2;
}

var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    Converters = { new JsonStringEnumConverter() },
    WriteIndented = true,
};

BenchmarkConfig config;
try
{
    config = JsonSerializer.Deserialize<BenchmarkConfig>(File.ReadAllText(arguments[0]), jsonOptions)
        ?? throw new JsonException("Fichier vide.");
}
catch (Exception exception) when (exception is IOException or JsonException)
{
    Console.Error.WriteLine($"Configuration illisible : {exception.Message}");
    return 2;
}

var folder = Path.GetFullPath(config.Tickets);
if (!Directory.Exists(folder))
{
    Console.Error.WriteLine($"Dossier des tickets introuvable : {folder}");
    return 2;
}

if (InsideGitWorkTree(folder))
{
    Console.Error.WriteLine("Le dossier des tickets est dans un dépôt Git. Ces tickets contiennent des données personnelles : place-les hors du dépôt.");
    return 2;
}

if (config.Models.Count == 0)
{
    Console.Error.WriteLine("Aucun modèle dans la configuration.");
    return 2;
}

var images = Directory.EnumerateFiles(folder)
    .Where(path => MimeOf(path) is not null)
    .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
    .ToList();
if (images.Count == 0)
{
    Console.Error.WriteLine($"Aucune image (.jpg, .png, .webp) dans {folder}");
    return 2;
}

using var http = new HttpClient();

if (draftsOnly)
{
    return await WriteDraftsAsync(config.Models[0], images);
}

var tickets = new List<(string Name, string ImagePath, ExtractedReceipt Truth)>();
foreach (var image in images)
{
    var truthPath = Path.ChangeExtension(image, ".verite.json");
    var name = Path.GetFileNameWithoutExtension(image);
    if (!File.Exists(truthPath))
    {
        Console.Error.WriteLine($"Ignoré (pas de saisie de référence {Path.GetFileName(truthPath)}) : {name}");
        continue;
    }

    var parsed = ExtractionParser.Parse(File.ReadAllText(truthPath));
    if (!parsed.IsValid)
    {
        Console.Error.WriteLine($"Ignoré (saisie de référence invalide) : {name} : {string.Join(" ", parsed.Problems)}");
        continue;
    }

    tickets.Add((name, image, parsed.Receipt!));
}

if (tickets.Count == 0)
{
    Console.Error.WriteLine("Aucun ticket avec saisie de référence. Lance d'abord avec --brouillons, corrige les fichiers, puis renomme-les en .verite.json.");
    return 2;
}

var results = Path.Combine(folder, "resultats");
Directory.CreateDirectory(results);
var report = new List<(ModelSummary Summary, IReadOnlyList<TicketRun> Runs)>();

foreach (var model in config.Models)
{
    var extractor = await CreateExtractorAsync(model);
    if (extractor is null)
    {
        continue;
    }

    Console.Error.WriteLine($"== {model.Name} ({model.Model}) : {tickets.Count} ticket(s)");
    var runs = new List<TicketRun>();
    var modelFolder = Path.Combine(results, SafeName(model.Name));
    Directory.CreateDirectory(modelFolder);

    foreach (var (name, imagePath, truth) in tickets)
    {
        var image = new ExtractionImage(Convert.ToBase64String(await File.ReadAllBytesAsync(imagePath)), MimeOf(imagePath)!);
        var clock = Stopwatch.StartNew();
        var result = await extractor.ExtractAsync(image);
        clock.Stop();

        var comparison = result.Receipt is null
            ? ExtractionComparer.CompareFailed(truth)
            : ExtractionComparer.Compare(truth, result.Receipt);
        runs.Add(new TicketRun(name, result, clock.Elapsed, comparison));
        await File.WriteAllTextAsync(Path.Combine(modelFolder, name + ".reponse.txt"), result.RawResponse ?? $"({result.Status})");
        Console.Error.WriteLine($"   {name} : {(result.IsSuccess ? (comparison.NeedsNoCorrection ? "exact" : "à corriger") : result.Status.ToString())} en {clock.Elapsed.TotalSeconds:0.0} s");
    }

    ModelPricing? pricing = model.InputPricePerMillion is { } input && model.OutputPricePerMillion is { } output
        ? new ModelPricing(input, output, model.Currency)
        : null;
    report.Add((ModelSummary.From(model.Name, model.Model, runs, pricing), runs));
}

if (report.Count == 0)
{
    Console.Error.WriteLine("Aucun modèle utilisable : vérifie les variables d'environnement des clés.");
    return 2;
}

var now = DateTimeOffset.Now;
var markdown = BenchmarkReport.Build(now, report);
var reportPath = Path.Combine(results, $"rapport-{now:yyyyMMdd-HHmm}.md");
await File.WriteAllTextAsync(reportPath, markdown);
Console.WriteLine(markdown);
Console.Error.WriteLine($"Rapport écrit : {reportPath}");
return 0;

// ---------------------------------------------------------------------------------------------

async Task<AiReceiptExtractor?> CreateExtractorAsync(ModelConfig model)
{
    var key = Environment.GetEnvironmentVariable(model.ApiKeyVariable);
    if (string.IsNullOrWhiteSpace(key))
    {
        Console.Error.WriteLine($"Ignoré : la variable d'environnement « {model.ApiKeyVariable} » est vide ({model.Name}).");
        return null;
    }

    var settings = new InMemoryRepository<AppSettings>(TimeProvider.System);
    var service = new AiConfigService(settings, new MemoryOnlyCipher(), new AiConnectionTester(http));
    var saved = await service.SaveAsync(new AiConfigInput(
        AiPresets.CustomId, model.Protocol, model.Endpoint, model.Model, model.ReadsImages, false, model.StructuredOutput,
        key, "phrase-de-l-outil"));
    if (!saved.Saved)
    {
        Console.Error.WriteLine($"Ignoré : réglages invalides pour {model.Name} ({string.Join(", ", saved.Errors)}).");
        return null;
    }

    return new AiReceiptExtractor(service, http, TimeSpan.FromMinutes(5));
}

async Task<int> WriteDraftsAsync(ModelConfig model, List<string> imagePaths)
{
    var extractor = await CreateExtractorAsync(model);
    if (extractor is null)
    {
        return 2;
    }

    foreach (var image in imagePaths)
    {
        var name = Path.GetFileNameWithoutExtension(image);
        if (File.Exists(Path.ChangeExtension(image, ".verite.json")))
        {
            continue;
        }

        var result = await extractor.ExtractAsync(
            new ExtractionImage(Convert.ToBase64String(await File.ReadAllBytesAsync(image)), MimeOf(image)!));
        if (result.Receipt is null)
        {
            Console.Error.WriteLine($"{name} : pas de brouillon ({result.Status})");
            continue;
        }

        var draft = Path.ChangeExtension(image, ".brouillon.json");
        await File.WriteAllTextAsync(draft, JsonSerializer.Serialize(result.Receipt, jsonOptions));
        Console.Error.WriteLine($"{name} : brouillon écrit. Corrige-le à la main d'après le ticket, puis renomme-le en .verite.json.");
    }

    return 0;
}

static string? MimeOf(string path) => Path.GetExtension(path).ToLowerInvariant() switch
{
    ".jpg" or ".jpeg" => "image/jpeg",
    ".png" => "image/png",
    ".webp" => "image/webp",
    _ => null,
};

static string SafeName(string name) =>
    string.Concat(name.Select(character => char.IsLetterOrDigit(character) || character is '-' or '_' ? character : '_'));

static bool InsideGitWorkTree(string path)
{
    for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
    {
        if (Directory.Exists(Path.Combine(directory.FullName, ".git")) || File.Exists(Path.Combine(directory.FullName, ".git")))
        {
            return true;
        }
    }

    return false;
}

/// <summary>Chiffrement sans effet : l'outil garde la clé en mémoire le temps de la mesure et n'écrit rien.</summary>
internal sealed class MemoryOnlyCipher : ISecretCipher
{
    public Task<string> EncryptAsync(string passphrase, string plaintext, CancellationToken cancellationToken = default) =>
        Task.FromResult("non-persisté");

    public Task<string?> DecryptAsync(string passphrase, string encrypted, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
