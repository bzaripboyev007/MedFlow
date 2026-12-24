#nullable enable
using System.Collections.Concurrent;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using Microsoft.Extensions.Options;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices;

/// <summary>Yo'riqnoma vektorlari bir marta hisoblanadi va jarayon ishlaguncha xotirada turadi (singleton).</summary>
public sealed class LeafletVectorCache : ConcurrentDictionary<string, float[][]> { }

/// <summary>
/// RAG'ning "R" qismi (retrieval): savolga eng yaqin yo'riqnoma bo'laklarini topadi.
///   1) chunking  - yo'riqnoma bo'limlarga bo'lingan, uzun bo'lim yana bo'linadi;
///   2) kalit so'z - savoldagi so'zlar lug'at orqali inglizcha atamaga o'tadi, kam uchraydigan atama ko'proq ball beradi;
///   3) embedding - savol va bo'lak vektorlari orasidagi burchak (cosine), model sozlangan bo'lsa;
///   4) hybrid    - ikkala ro'yxat o'rinlari bo'yicha birlashtiriladi (Reciprocal Rank Fusion).
/// Bir necha o'n bo'lak uchun xotiradagi qidiruv yetadi. Minglab bo'lak bo'lganda pgvector'ga o'tkaziladi.
/// </summary>
public sealed class LeafletSearch
{
    public const int MaxChunkLength = 900;
    private const int RrfConstant = 60;

    private readonly ILeafletSource _source;
    private readonly IAiModel _model;
    private readonly LeafletVectorCache _vectors;
    private readonly MedicineQaOptions _options;

    public LeafletSearch(ILeafletSource source, IAiModel model, LeafletVectorCache vectors, IOptions<MedicineQaOptions> options)
    {
        _source = source;
        _model = model;
        _vectors = vectors;
        _options = options.Value;
    }

    public async Task<List<LeafletPassage>> FindAsync(Leaflet leaflet, string question, int take, CancellationToken ct = default)
    {
        var chunks = Split(leaflet);
        var rankings = new List<List<int>> { RankByKeywords(chunks, question) };
        if (_options.HasEmbeddingModel)
        {
            rankings.Add(await RankByVectorsAsync(leaflet, chunks, question, ct));
        }

        // RRF: har ro'yxatdagi o'rni uchun 1/(60+o'rin) ball. Ikkala usulda ham yuqori turgan bo'lak yutadi.
        return rankings
            .SelectMany(ranking => ranking.Select((chunk, place) => (chunk, score: 1.0 / (RrfConstant + place + 1))))
            .GroupBy(x => x.chunk)
            .OrderByDescending(g => g.Sum(x => x.score)).ThenBy(g => g.Key)
            .Take(take)
            .Select((g, i) => new LeafletPassage(i + 1, chunks[g.Key].Title, chunks[g.Key].Text))
            .ToList();
    }

    /// <summary>Uzun bo'lim qator chegarasida bo'linadi; har bo'lak o'z sarlavhasini saqlaydi.</summary>
    public static List<LeafletSection> Split(Leaflet leaflet)
    {
        var chunks = new List<LeafletSection>();
        foreach (var section in leaflet.Sections)
        {
            var current = "";
            foreach (var line in section.Text.Split('\n'))
            {
                if (current.Length > 0 && current.Length + line.Length > MaxChunkLength)
                {
                    chunks.Add(section with { Text = current });
                    current = "";
                }

                current = current.Length == 0 ? line : current + "\n" + line;
            }

            if (current.Length > 0) chunks.Add(section with { Text = current });
        }

        return chunks;
    }

    private List<int> RankByKeywords(List<LeafletSection> chunks, string question)
    {
        var normalized = LeafletText.Normalize(question);
        var terms = _source.Glossary
            .Where(g => g.Stems.Any(stem => LeafletText.HasTerm(normalized, LeafletText.Normalize(stem))))
            .SelectMany(g => g.Terms)
            .Concat(LeafletText.Words(question).Where(w => w.Length >= 5)) // "aspirin" kabi umumiy so'zlar
            .Distinct()
            .ToList();
        var titles = chunks.Select(c => LeafletText.Normalize(c.Title)).ToList();
        var texts = chunks.Select(c => LeafletText.Normalize(c.Text)).ToList();
        var scores = new double[chunks.Count];

        foreach (var term in terms)
        {
            var hits = Enumerable.Range(0, chunks.Count)
                .Select(i => (LeafletText.HasTerm(titles[i], term) ? 2 : 0) + (LeafletText.HasTerm(texts[i], term) ? 1 : 0))
                .ToList();
            var found = hits.Count(h => h > 0);
            if (found == 0) continue;

            var rarity = Math.Log(1 + (double)chunks.Count / found); // IDF: kam uchragan atama qimmatroq
            for (var i = 0; i < chunks.Count; i++) scores[i] += hits[i] * rarity;
        }

        return Enumerable.Range(0, chunks.Count).Where(i => scores[i] > 0).OrderByDescending(i => scores[i]).ToList();
    }

    private async Task<List<int>> RankByVectorsAsync(Leaflet leaflet, List<LeafletSection> chunks, string question, CancellationToken ct)
    {
        var key = $"{_options.EmbeddingModel}|{leaflet.Id}|{leaflet.Revised}";
        if (!_vectors.TryGetValue(key, out var vectors))
        {
            vectors = await _model.EmbedAsync(chunks.Select(c => c.Title + "\n" + c.Text).ToList(), ct);
            _vectors[key] = vectors;
        }

        var query = (await _model.EmbedAsync(new[] { question }, ct))[0];
        return Enumerable.Range(0, chunks.Count).OrderByDescending(i => Cosine(query, vectors[i])).ToList();
    }

    public static double Cosine(float[] a, float[] b)
    {
        double dot = 0, lengthA = 0, lengthB = 0;
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            dot += a[i] * b[i];
            lengthA += a[i] * a[i];
            lengthB += b[i] * b[i];
        }

        return lengthA == 0 || lengthB == 0 ? 0 : dot / Math.Sqrt(lengthA * lengthB);
    }
}
