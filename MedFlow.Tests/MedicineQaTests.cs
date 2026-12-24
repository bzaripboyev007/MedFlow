using System.Net;
using System.Text;
using System.Text.Json;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.MedicineQaServices;
using MedFlow.Application.MedFlowServis.MedicineQaServices.Concrete;
using MedFlow.DataLayer.Repository.Persistence;
using MedFlow.Domain.Entities;
using MedFlow.Infrastructure.MedicineQa;
using MedicineQa.Eval;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MedFlow.Tests;

/// <summary>Dori savol-javobi: qidiruv sifati va javobni tekshirish qoidalari. Haqiqiy model chaqirilmaydi.</summary>
[Collection("db")]
public class MedicineQaTests
{
    private static readonly JsonLeafletSource Source = new();
    private static readonly MedicineQaOptions NoModel = new() { Enabled = true };
    private static readonly MedicineQaOptions WithModel = new() { Enabled = true, BaseUrl = "http://test/v1", ChatModel = "chat", EmbeddingModel = "embed" };
    private readonly TestDatabase _db;

    public MedicineQaTests(TestDatabase db) => _db = db;

    private static Leaflet Ibuprofen => Source.Leaflets.Single(l => l.Id == "ibuprofen");

    private static LeafletSearch Search(MedicineQaOptions options, IAiModel? model = null)
        => new(Source, model ?? new FakeAiModel(), new LeafletVectorCache(), Options.Create(options));

    private static MedicineQaService Service(IServiceProvider sp, MedicineQaOptions options, IAiModel? model = null)
    {
        model ??= new FakeAiModel();
        var answerer = new LeafletAnswerer(Search(options, model), model, Options.Create(options), NullLogger<LeafletAnswerer>.Instance);
        return new MedicineQaService(sp.GetRequiredService<IUnitOfWork>(), Source, answerer, Options.Create(options), NullLogger<MedicineQaService>.Instance);
    }

    private static async Task<int> AddIbuprofenAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<MedFlowDbContext>();
        var medicine = new Medicine { Name = "Ibuprofen 200 mg " + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant(), Unit = "dona", ActiveIngredient = "ibuprofen" };
        db.Add(medicine);
        await db.SaveChangesAsync();
        return medicine.Id;
    }

    // --- Savollar to'plami va qidiruv ---

    [Fact]
    public void EvalQuestions_ExpectedFactsExistInLeaflets()
    {
        foreach (var q in EvalQuestion.LoadAll().Where(q => q.Answerable))
        {
            var sections = Source.Leaflets.Single(l => l.Id == q.Leaflet).Sections.Where(s => q.Sections.Contains(s.Title)).ToList();
            Assert.Equal(q.Sections.Count, sections.Count);
            Assert.True(sections.Any(s => q.ContainsFact(s.Text)), $"{q.Id}: kutilgan jumla yo'riqnomada yo'q");
        }
    }

    /// <summary>
    /// Kalit so'z qidiruvi yomonlashsa shu test yiqiladi. "casual" savollar kirmaydi: ularni kalit so'z topa olmaydi,
    /// embedding kerak (natijasi tools/MedicineQa.Eval da o'lchanadi).
    /// </summary>
    [Fact]
    public async Task KeywordSearch_FindsRightSection()
    {
        var missed = new List<string>();
        foreach (var q in EvalQuestion.LoadAll().Where(q => q.Answerable && q.Split != "casual"))
        {
            var passages = await Search(NoModel).FindAsync(Source.Leaflets.Single(l => l.Id == q.Leaflet), q.Question, 5);
            if (!q.IsFoundIn(passages)) missed.Add($"{q.Id}: {q.Question}");
        }

        Assert.Empty(missed);
    }

    [Fact]
    public async Task HybridSearch_FindsByMeaning_WhenKeywordsDoNotMatch()
    {
        const string question = "davleniyasi bor odamga mumkinmi"; // lug'atda "davleniye" yo'q
        var model = new FakeAiModel { Embed = text => text == question || text.Contains("high blood pressure") ? new[] { 1f, 0f } : new[] { 0f, 1f } };

        Assert.Empty(await Search(NoModel).FindAsync(Ibuprofen, question, 5));
        Assert.Contains("high blood pressure", (await Search(WithModel, model).FindAsync(Ibuprofen, question, 5))[0].Text);
    }

    [Fact]
    public void Split_KeepsTitleAndLosesNothing()
    {
        var lines = Enumerable.Range(1, 60).Select(i => $"- qoida raqami {i} va uning izohi").ToList();
        var chunks = LeafletSearch.Split(Ibuprofen with { Sections = new[] { new LeafletSection("Uzun", string.Join('\n', lines)) } });

        Assert.True(chunks.Count > 1);
        Assert.All(chunks, c => { Assert.Equal("Uzun", c.Title); Assert.True(c.Text.Length <= LeafletSearch.MaxChunkLength + 1); });
        Assert.Equal(lines, chunks.SelectMany(c => c.Text.Split('\n')));
    }

    // --- Qaysi doriga qaysi yo'riqnoma ---

    [Theory]
    [InlineData("Ibuprofen 200 mg", "dona", "ibuprofen", true)]
    [InlineData("Нурофен 200мг", "dona", "ибупрофен, НПВС", true)]
    [InlineData("Ibuprofen", "dona", "Ibuprofen 200 mg", true)]
    [InlineData("Ibuprofen 400 mg", "dona", "ibuprofen", false)]              // boshqa doza
    [InlineData("Ibuprofen", "dona", "ibuprofen 400mg", false)]
    [InlineData("Ibuprofen 0,2 g", "dona", "ibuprofen", true)]
    [InlineData("Ibuprofen sirop 100mg/5ml", "flakon", "ibuprofen", false)]   // boshqa shakl
    [InlineData("Ibuprofen", "ampula", "ibuprofen", false)]
    [InlineData("Ibuklin", "dona", "ibuprofen, paratsetamol", false)]         // ikki modda
    [InlineData("Dori", "dona", "ibuprofen, kofein", false)]
    [InlineData("Ibuprofen 200 mg", "dona", null, false)]                     // modda yozilmagan
    [InlineData("Sefazolin", "flakon", "sefazolin", false)]                   // yo'riqnoma yo'q
    public void Matcher_RefusesWhenLeafletMayNotFit(string name, string unit, string? ingredient, bool expected)
    {
        var (leaflet, error) = LeafletMatcher.Find(Source.Leaflets, name, unit, ingredient);
        Assert.Equal(expected, leaflet is not null);
        Assert.Equal(expected, error is null);
    }

    // --- Model javobini tekshirish ---

    private static readonly LeafletPassage[] Passages =
    {
        new(1, "Directions", "- take 1 tablet every 4 to 6 hours while symptoms persist\n- do not exceed 6 tablets in 24 hours, unless directed by a doctor"),
        new(2, "Do not use", "- right before or after heart surgery"),
    };

    [Theory]
    [InlineData("""{"found":true,"answer":"24 soatda 6 tadan oshmasin.","quotes":[{"source":1,"text":"do not exceed 6 tablets in 24 hours"}]}""", true)]
    [InlineData("""```json {"found":true,"answer":"Yo'q.","quotes":[{"source":2,"text":"right before or after heart surgery"}]} ```""", true)]
    [InlineData("""{"found":true,"answer":"24 soatda 8 tadan oshmasin.","quotes":[{"source":1,"text":"do not exceed 6 tablets in 24 hours"}]}""", false)] // o'ylab topilgan raqam
    [InlineData("""{"found":true,"answer":"Mumkin.","quotes":[{"source":1,"text":"safe for children of any age"}]}""", false)]                          // o'ylab topilgan iqtibos
    [InlineData("""{"found":true,"answer":"Yo'q.","quotes":[{"source":1,"text":"right before or after heart surgery"}]}""", false)]                      // manba raqami noto'g'ri
    [InlineData("""{"found":true,"answer":"Mumkin.","quotes":[]}""", false)]
    [InlineData("""{"found":true,"answer":"Mumkin.","quotes":[{"source":1,"text":"take"}]}""", false)]                                                   // juda qisqa
    [InlineData("""{"found":false}""", false)]
    [InlineData("Albatta, ichsangiz bo'ladi!", false)]
    [InlineData("""{"found":tru""", false)]
    public void Guard_AcceptsOnlyAnswersBackedByLeaflet(string modelJson, bool accepted)
        => Assert.Equal(accepted, AnswerGuard.Check(modelJson, Passages, out _) is not null);

    // --- Servis (haqiqiy baza bilan) ---

    [Fact]
    public async Task Ask_Disabled_ReturnsError()
    {
        await using var scope = _db.NewScope();
        var service = Service(scope.ServiceProvider, new MedicineQaOptions());
        Assert.Null(await service.AskAsync(new AskMedicineRequest { MedicineId = 1, Question = "Necha marta ichiladi?" }));
        Assert.False(service.IsValid);
    }

    [Fact]
    public async Task Ask_WithoutModel_ShowsLeafletPassagesWithSource()
    {
        await using var scope = _db.NewScope();
        var id = await AddIbuprofenAsync(scope.ServiceProvider);
        var service = Service(scope.ServiceProvider, NoModel);

        var answer = await service.AskAsync(new AskMedicineRequest { MedicineId = id, Question = "Yurak operatsiyasidan oldin berish mumkinmi?" });

        Assert.Equal(MedicineAnswerKind.PassagesOnly, answer!.Kind);
        Assert.Contains(answer.Quotes, q => q.Text.Contains("right before or after heart surgery"));
        Assert.StartsWith("https://dailymed.nlm.nih.gov/", answer.SourceUrl);
    }

    [Fact]
    public async Task Ask_WithModel_ReturnsCheckedAnswer_AndRefusesInventedOne()
    {
        await using var scope = _db.NewScope();
        var id = await AddIbuprofenAsync(scope.ServiceProvider);
        var request = new AskMedicineRequest { MedicineId = id, Question = "Bir kunda ko'pi bilan nechta?" };
        // Soxta model to'g'ri bo'lakni promptdan topib iqtibos keltiradi
        var honest = new FakeAiModel
        {
            Complete = prompt => JsonSerializer.Serialize(new
            {
                found = true, answer = "24 soatda 6 tadan oshmasin.",
                quotes = new[] { new { source = SourceNumber(prompt, "do not exceed 6 tablets"), text = "do not exceed 6 tablets in 24 hours" } }
            })
        };
        var inventing = new FakeAiModel { Complete = _ => """{"found":true,"answer":"Kuniga 12 ta mumkin.","quotes":[{"source":1,"text":"take 12 tablets a day"}]}""" };

        var good = await Service(scope.ServiceProvider, WithModel, honest).AskAsync(request);
        var bad = await Service(scope.ServiceProvider, WithModel, inventing).AskAsync(request);

        Assert.Equal(MedicineAnswerKind.AiAnswer, good!.Kind);
        Assert.Equal("Directions", Assert.Single(good.Quotes).Section);
        Assert.Equal(MedicineAnswerKind.NotFound, bad!.Kind);
        Assert.Equal(LeafletAnswerer.NotFoundText, bad.Answer);
        Assert.Empty(bad.Quotes);
    }

    [Theory]
    [InlineData("+998 90 123 45 67 raqamli bemorga mumkinmi?")]
    [InlineData("901234567 ga berish mumkinmi")]
    public async Task Ask_WithPhoneNumber_NeverReachesModel(string question)
    {
        await using var scope = _db.NewScope();
        var id = await AddIbuprofenAsync(scope.ServiceProvider);
        var model = new FakeAiModel();
        var service = Service(scope.ServiceProvider, WithModel, model);

        Assert.Null(await service.AskAsync(new AskMedicineRequest { MedicineId = id, Question = question }));
        Assert.False(service.IsValid);
        Assert.Equal(0, model.Calls);
    }

    [Fact]
    public async Task Ask_ModelDown_ReturnsErrorInsteadOfException()
    {
        await using var scope = _db.NewScope();
        var id = await AddIbuprofenAsync(scope.ServiceProvider);
        var service = Service(scope.ServiceProvider, WithModel, new FakeAiModel { Complete = _ => throw new AiModelException("o'chiq") });

        Assert.Null(await service.AskAsync(new AskMedicineRequest { MedicineId = id, Question = "Necha soatda ichiladi?" }));
        Assert.Contains("AI modeli javob bermadi", service.GetAllErrors());
    }

    // --- HTTP klient ---

    [Fact]
    public async Task HttpModel_SendsOpenAiFormat_AndKeepsEmbeddingOrder()
    {
        var handler = new FakeHandler(request => request.RequestUri!.AbsolutePath.EndsWith("/embeddings")
            ? """{"data":[{"index":1,"embedding":[2]},{"index":0,"embedding":[1]}]}"""
            : """{"choices":[{"message":{"role":"assistant","content":"{\"found\":false}"}}]}""");
        var options = new MedicineQaOptions { BaseUrl = "http://test/v1/", ApiKey = "kalit", ChatModel = "chat", EmbeddingModel = "embed" };
        var model = new OpenAiCompatibleModel(new HttpClient(handler), Options.Create(options));

        Assert.Equal("{\"found\":false}", await model.CompleteJsonAsync("tizim", "savol"));
        Assert.Equal(new[] { 1f, 2f }, (await model.EmbedAsync(new[] { "a", "b" })).Select(v => v[0]));
        Assert.Equal("/v1/chat/completions", handler.Paths[0]);
        Assert.Equal("Bearer kalit", handler.Authorization);
        using var chat = JsonDocument.Parse(handler.Bodies[0]);
        Assert.Equal("chat", chat.RootElement.GetProperty("model").GetString());
        Assert.Equal(2, chat.RootElement.GetProperty("messages").GetArrayLength());
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "{}")]
    [InlineData(HttpStatusCode.OK, "<html>")]
    [InlineData(HttpStatusCode.OK, "{}")]
    public async Task HttpModel_BadResponse_ThrowsAiModelException(HttpStatusCode status, string body)
    {
        var model = new OpenAiCompatibleModel(new HttpClient(new FakeHandler(_ => body, status)), Options.Create(WithModel));
        await Assert.ThrowsAsync<AiModelException>(() => model.CompleteJsonAsync("tizim", "savol"));
        await Assert.ThrowsAsync<AiModelException>(() => model.EmbedAsync(new[] { "a" }));
    }

    private static int SourceNumber(string prompt, string text)
    {
        var before = prompt[..prompt.IndexOf(text, StringComparison.Ordinal)];
        var open = before.LastIndexOf('[');
        return int.Parse(before[(open + 1)..before.IndexOf(']', open)]);
    }

    private sealed class FakeAiModel : IAiModel
    {
        public Func<string, string> Complete { get; init; } = _ => """{"found":false}""";
        public Func<string, float[]> Embed { get; init; } = _ => new[] { 1f };
        public int Calls { get; private set; }

        public Task<string> CompleteJsonAsync(string systemPrompt, string userPrompt, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(Complete(userPrompt));
        }

        public Task<float[][]> EmbedAsync(IReadOnlyList<string> texts, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(texts.Select(Embed).ToArray());
        }
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, string> respond, HttpStatusCode status = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string> Paths { get; } = new();
        public List<string> Bodies { get; } = new();
        public string? Authorization { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Paths.Add(request.RequestUri!.AbsolutePath);
            Bodies.Add(await request.Content!.ReadAsStringAsync(ct));
            Authorization = request.Headers.Authorization?.ToString();
            return new HttpResponseMessage(status) { Content = new StringContent(respond(request), Encoding.UTF8, "application/json") };
        }
    }
}
