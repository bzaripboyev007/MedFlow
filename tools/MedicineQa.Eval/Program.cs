// Dori savol-javobi sifatini o'lchaydi: dotnet run --project tools/MedicineQa.Eval
// Model sozlanmagan bo'lsa faqat qidiruv, sozlangan bo'lsa javoblar ham tekshiriladi. Sifat chegaradan tushsa kod 1 qaytadi.
using System.Text.RegularExpressions;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.MedicineQaServices;
using MedFlow.Infrastructure.MedicineQa;
using MedicineQa.Eval;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

const double MinRetrieval = 0.90;
const double MinCorrect = 0.80;

var config = new ConfigurationBuilder()
    .AddUserSecrets("7dbb0fa5-ca97-4526-bcac-99c3c3a12dea") // MedFlow loyihasining user-secrets'i
    .AddEnvironmentVariables()
    .AddCommandLine(args)
    .Build();
var services = new ServiceCollection();
services.AddLogging();
services.Configure<MedicineQaOptions>(config.GetSection(MedicineQaOptions.SectionName));
services.AddSingleton<ILeafletSource, JsonLeafletSource>();
services.AddHttpClient<IAiModel, OpenAiCompatibleModel>();
services.AddSingleton<LeafletVectorCache>();
services.AddScoped<LeafletSearch>();
services.AddScoped<LeafletAnswerer>();
await using var provider = services.BuildServiceProvider();
await using var scope = provider.CreateAsyncScope();

var options = scope.ServiceProvider.GetRequiredService<IOptions<MedicineQaOptions>>().Value;
var leaflets = scope.ServiceProvider.GetRequiredService<ILeafletSource>().Leaflets.ToDictionary(l => l.Id);
var search = scope.ServiceProvider.GetRequiredService<LeafletSearch>();
var answerer = scope.ServiceProvider.GetRequiredService<LeafletAnswerer>();
var questions = EvalQuestion.LoadAll();

Console.OutputEncoding = System.Text.Encoding.UTF8;
Console.WriteLine($"Qidiruv: kalit so'z{(options.HasEmbeddingModel ? " + " + options.EmbeddingModel : "")}, javob modeli: {(options.HasChatModel ? options.ChatModel : "yo'q")}\n");

var retrieval = new List<(string Split, bool Ok)>();
var first = new List<(string Split, bool Ok)>();
var answers = new List<(string Split, bool Answerable, bool Ok)>();
var wronglyAnswered = 0;
var modelErrors = 0;
foreach (var q in questions)
{
    try
    {
        await EvaluateAsync(q);
    }
    catch (AiModelException ex)
    {
        Console.WriteLine($"{q.Id}: MODEL XATOSI, {ex.Message}");
        if (++modelErrors < 3) continue;
        Console.WriteLine($"\nModel javob bermayapti. {options.BaseUrl} ishlayotganini va model nomlarini tekshiring.");
        return 2;
    }
}

Console.WriteLine();
Report($"Qidiruv (birinchi {options.PassageCount} bo'lakda to'g'ri bo'lim)", retrieval);
Report("Qidiruv (birinchi bo'lakning o'zi)", first);
var passed = modelErrors == 0 && Share(retrieval.Select(r => r.Ok)) >= MinRetrieval;
if (options.HasChatModel)
{
    Report("Javob bor savollar", answers.Where(a => a.Answerable).Select(a => (a.Split, a.Ok)));
    Report("Javob yo'q savollar (bilmayman deyishi kerak)", answers.Where(a => !a.Answerable).Select(a => (a.Split, a.Ok)));
    passed &= Share(answers.Where(a => a.Answerable).Select(a => a.Ok)) >= MinCorrect && wronglyAnswered == 0;
}

Console.WriteLine(passed ? "\nNATIJA: o'tdi" : "\nNATIJA: sifat chegaradan past");
return passed ? 0 : 1;

async Task EvaluateAsync(EvalQuestion q)
{
    var leaflet = leaflets[q.Leaflet];
    var notes = new List<string>();
    if (q.Answerable)
    {
        var passages = await search.FindAsync(leaflet, q.Question, options.PassageCount);
        var found = q.IsFoundIn(passages);
        retrieval.Add((q.Split, found));
        first.Add((q.Split, q.IsFoundIn(passages.Take(1))));
        notes.Add(found ? "qidiruv OK" : "QIDIRUV TOPMADI: " + string.Join(", ", passages.Select(p => p.Section)));
    }

    if (options.HasChatModel)
    {
        var answer = await answerer.AnswerAsync(leaflet, q.Question);
        var answered = answer.Kind == MedicineAnswerKind.AiAnswer;
        var ok = q.Answerable
            ? answered && answer.Quotes.Any(x => q.ContainsFact(x.Text)) && q.AnswerMustContain.All(n => Regex.IsMatch(answer.Text, $@"(?<!\d){n}(?!\d)"))
            : !answered;
        answers.Add((q.Split, q.Answerable, ok));
        if (!q.Answerable && answered) wronglyAnswered++;
        notes.Add((ok ? "javob OK: " : "JAVOB XATO: ") + answer.Text + (ok ? "" : $" (kutilgan: {q.Expected})"));
    }

    if (notes.Count > 0) Console.WriteLine($"{q.Id} [{q.Split}] {q.Leaflet}: {q.Question}\n     {string.Join("\n     ", notes)}");
}

static double Share(IEnumerable<bool> results) => results.Select(ok => ok ? 1.0 : 0.0).DefaultIfEmpty(1).Average();

static void Report(string title, IEnumerable<(string Split, bool Ok)> results)
{
    var list = results.ToList();
    Console.WriteLine($"{title}: {list.Count(r => r.Ok)}/{list.Count}"
        + string.Concat(list.GroupBy(r => r.Split).Select(g => $", {g.Key} {g.Count(r => r.Ok)}/{g.Count()}")));
}
