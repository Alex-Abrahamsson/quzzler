var builder = WebApplication.CreateBuilder(args);

var allowedOrigins = builder.Configuration.GetSection("AllowedOrigins").Get<string[]>()
    ?? throw new InvalidOperationException("Configure at least one AllowedOrigins value.");

builder.Services.Configure<Quzzler.Api.Firebase.FirebaseOptions>(
    builder.Configuration.GetSection(Quzzler.Api.Firebase.FirebaseOptions.SectionName));
builder.Services.AddHttpClient<Quzzler.Api.Firebase.RealtimeDatabaseClient>();
builder.Services.AddSingleton<Quzzler.Api.Questions.QuestionRepository>();
builder.Services.AddHostedService<Quzzler.Api.Questions.QuestionSeedService>();
builder.Services.AddScoped<Quzzler.Api.Rooms.RoomService>();
builder.Services.AddHostedService<Quzzler.Api.Rooms.RoomCleanupService>();
builder.Services.AddControllers();
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod());
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseCors("Frontend");
app.UseAuthorization();

app.MapControllers();
app.MapHealthChecks("/health");

app.Run();
