namespace Quzzler.Api.Questions;

public sealed class QuestionSeedService(
    QuestionRepository questions,
    ILogger<QuestionSeedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await questions.SeedIfEmptyAsync(stoppingToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Could not seed the question bank");
        }
    }
}
