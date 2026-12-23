using System.Text.Json;
using Google.Cloud.Firestore;
using Microsoft.Extensions.Options;
using Quzzler.Api.Firebase;
using Quzzler.Api.Rooms;

namespace Quzzler.Api.Questions;

public sealed record Question(
    string Text, string[]? Options, int CorrectIndex, string Category = "Allmänt",
    string Kind = "Choice", int[]? CorrectOrder = null, double? CorrectNumber = null, string? MediaUrl = null,
    string? CorrectAnswer = null, string[]? AcceptedAnswers = null);

public sealed class QuestionRepository
{
    private const string Collection = "questions";
    private const string JeopardyCollection = "jeopardyQuestions";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(5);

    private readonly Lazy<FirestoreDb> _db;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<QuestionRepository> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IReadOnlyList<Question> _cache = [];
    private IReadOnlyList<Question> _jeopardyCache = [];
    private DateTimeOffset _cachedAt = DateTimeOffset.MinValue;
    private DateTimeOffset _jeopardyCachedAt = DateTimeOffset.MinValue;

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

    public async Task<JeopardySetup?> PickJeopardyBoardAsync(CancellationToken ct) =>
        JeopardyRules.Build(await GetJeopardyQuestionsAsync(ct));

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
                _cache = ConvertQuestions(snapshot);
                _cachedAt = DateTimeOffset.UtcNow;
            }

            return _cache;
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<IReadOnlyList<Question>> GetJeopardyQuestionsAsync(CancellationToken ct)
    {
        if (DateTimeOffset.UtcNow - _jeopardyCachedAt < CacheDuration)
        {
            return _jeopardyCache;
        }

        await _lock.WaitAsync(ct);
        try
        {
            if (DateTimeOffset.UtcNow - _jeopardyCachedAt >= CacheDuration)
            {
                var snapshot = await _db.Value.Collection(JeopardyCollection).GetSnapshotAsync(ct);
                _jeopardyCache = ConvertQuestions(snapshot);
                _jeopardyCachedAt = DateTimeOffset.UtcNow;
            }

            return _jeopardyCache;
        }
        finally
        {
            _lock.Release();
        }
    }

    private static IReadOnlyList<Question> ConvertQuestions(QuerySnapshot snapshot) =>
        snapshot.Documents
            .Select(d => d.ConvertTo<QuestionDocument>())
            .Where(q => q.IsValid)
            .Select(q => new Question(q.Text, [.. q.Options], q.CorrectIndex,
                string.IsNullOrWhiteSpace(q.Category) ? "Allmänt" : q.Category.Trim(),
                q.Kind, q.CorrectOrder?.ToArray(), q.CorrectNumber, q.MediaUrl,
                q.Kind == "Text" ? q.Answer : null,
                q.Kind == "Text" ? [.. q.AcceptedAnswers] : null))
            .ToList();

    // Seeds the general question bank, format examples, and Jeopardy collection when empty.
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

        var jeopardyCollection = _db.Value.Collection(JeopardyCollection);
        var existingJeopardy = await jeopardyCollection.Limit(1).GetSnapshotAsync(ct);
        if (existingJeopardy.Count == 0)
        {
            var jeopardyPath = Path.Combine(_environment.ContentRootPath, "Data", "jeopardyQuestions.seed.json");
            await using var jeopardyFile = File.OpenRead(jeopardyPath);
            var jeopardyQuestions = await JsonSerializer.DeserializeAsync<List<QuestionDocument>>(
                jeopardyFile, JsonSerializerOptions.Web, ct) ?? [];
            var validJeopardyQuestions = jeopardyQuestions.Where(q => q.IsValid).ToArray();
            var setup = JeopardyRules.Build(validJeopardyQuestions.Select(q => new Question(
                q.Text, [.. q.Options], q.CorrectIndex,
                string.IsNullOrWhiteSpace(q.Category) ? "Allmänt" : q.Category.Trim(),
                q.Kind, q.CorrectOrder?.ToArray(), q.CorrectNumber, q.MediaUrl,
                q.Answer, [.. q.AcceptedAnswers])).ToArray());
            if (setup is null)
                throw new InvalidOperationException("Jeopardy seed must contain six categories with five valid questions each.");

            var jeopardyBatch = _db.Value.StartBatch();
            foreach (var question in validJeopardyQuestions)
                jeopardyBatch.Create(jeopardyCollection.Document(), question);
            await jeopardyBatch.CommitAsync(ct);
            _logger.LogInformation("Seeded {Count} questions into Firestore collection {Collection}",
                validJeopardyQuestions.Length, JeopardyCollection);
        }

        _cachedAt = DateTimeOffset.MinValue;
        _jeopardyCachedAt = DateTimeOffset.MinValue;
        _logger.LogInformation("Added {Count} format starter questions", added);
    }
}
