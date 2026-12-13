using System.Text.Json;
using Google.Cloud.Firestore;
using Microsoft.Extensions.Options;
using Quzzler.Api.Firebase;

namespace Quzzler.Api.Questions;

public sealed record Question(
    string Text, string[]? Options, int CorrectIndex, string Category = "Allmänt",
    string Kind = "Choice", int[]? CorrectOrder = null, double? CorrectNumber = null, string? MediaUrl = null);

public sealed class QuestionRepository
{
    private const string Collection = "questions";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    private readonly Lazy<FirestoreDb> _db;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<QuestionRepository> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IReadOnlyList<Question> _cache = [];
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;

    public QuestionRepository(
        IOptions<FirebaseOptions> options,
        IWebHostEnvironment environment,
        ILogger<QuestionRepository> logger)
    {
        _environment = environment;
        _logger = logger;
        _db = new(() => new FirestoreDbBuilder
        {
            ProjectId = options.Value.ProjectId,
            GoogleCredential = FirebaseCredentials.Load(options.Value),
        }.Build());
    }

    public async Task<IReadOnlyList<Question>> PickRandomAsync(
        int count, CancellationToken ct, string kind = "Choice", IReadOnlySet<string>? excludedTexts = null)
    {
        var all = await GetAllAsync(ct);
        return all.Where(q => q.Kind == kind && (excludedTexts is null || !excludedTexts.Contains(q.Text)))
            .OrderBy(_ => Random.Shared.Next()).Take(count).ToList();
    }

    private async Task<IReadOnlyList<Question>> GetAllAsync(CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow - _cachedAt < CacheDuration)
        {
            return _cache;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow - _cachedAt >= CacheDuration)
            {
                var snapshot = await _db.Value.Collection(Collection).GetSnapshotAsync(ct);
                _cache = snapshot.Documents
                    .Select(d => d.ConvertTo<QuestionDocument>())
                    .Where(q => q.IsValid)
                    .Select(q => new Question(q.Text, [.. q.Options], q.CorrectIndex,
                        string.IsNullOrWhiteSpace(q.Category) ? "Allmänt" : q.Category.Trim(),
                        q.Kind, q.CorrectOrder?.ToArray(), q.CorrectNumber, q.MediaUrl))
                    .ToList();
                _cachedAt = DateTimeOffset.UtcNow;
            }

            return _cache;
        }
        finally
        {
            _lock.Release();
        }
    }

    // Fills an empty question bank with the starter questions in Data/questions.seed.json.
    public async Task SeedIfEmptyAsync(CancellationToken ct)
    {
        var collection = _db.Value.Collection(Collection);
        var existing = await collection.Limit(1).GetSnapshotAsync(ct);
        if (existing.Count == 0)
        {
            var path = Path.Combine(_environment.ContentRootPath, "Data", "questions.seed.json");
            await using var file = File.OpenRead(path);
            var questions = await JsonSerializer.DeserializeAsync<List<QuestionDocument>>(
                file, JsonSerializerOptions.Web, ct) ?? [];
            var batch = _db.Value.StartBatch();
            foreach (var question in questions.Where(q => q.IsValid))
                batch.Create(collection.Document(), question);
            await batch.CommitAsync(ct);
            _logger.LogInformation("Seeded {Count} questions into Firestore", questions.Count);
        }

        var formatsPath = Path.Combine(_environment.ContentRootPath, "Data", "questions.formats.seed.json");
        await using var formatsFile = File.OpenRead(formatsPath);
        var formats = await JsonSerializer.DeserializeAsync<Dictionary<string, QuestionDocument>>(
            formatsFile, JsonSerializerOptions.Web, ct)
            ?? throw new InvalidOperationException("Format seed is missing.");
        var formatBatch = _db.Value.StartBatch();
        var added = 0;
        foreach (var (id, question) in formats)
        {
            if (!question.IsValid) throw new InvalidOperationException($"Invalid format seed: {id}.");
            var reference = collection.Document(id);
            if ((await reference.GetSnapshotAsync(ct)).Exists) continue;
            formatBatch.Create(reference, question);
            added++;
        }
        if (added > 0) await formatBatch.CommitAsync(ct);
        _cachedAt = DateTimeOffset.MinValue;
        _logger.LogInformation("Added {Count} format starter questions", added);
    }
}
