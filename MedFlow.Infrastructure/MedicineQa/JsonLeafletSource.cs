#nullable enable
using System.Text.Json;
using MedFlow.Application.Common.Interfaces;
using MedFlow.Application.MedFlowServis.MedicineQaServices;

namespace MedFlow.Infrastructure.MedicineQa;

/// <summary>Yo'riqnomalar va lug'at DLL ichiga joylangan (EmbeddedResource). Yangi dori - Leaflets/ ga yangi JSON fayl.</summary>
public sealed class JsonLeafletSource : ILeafletSource
{
    public IReadOnlyList<Leaflet> Leaflets { get; }
    public IReadOnlyList<GlossaryEntry> Glossary { get; }

    public JsonLeafletSource()
    {
        var names = typeof(JsonLeafletSource).Assembly.GetManifestResourceNames();
        Leaflets = names.Where(n => n.Contains(".MedicineQa.Leaflets.")).OrderBy(n => n).Select(Read<Leaflet>).ToList();
        Glossary = Read<List<GlossaryEntry>>(names.Single(n => n.EndsWith(".MedicineQa.glossary.json")));
    }

    private static T Read<T>(string name)
    {
        using var stream = typeof(JsonLeafletSource).Assembly.GetManifestResourceStream(name)!;
        return JsonSerializer.Deserialize<T>(stream, new JsonSerializerOptions(JsonSerializerDefaults.Web))
               ?? throw new InvalidOperationException($"{name} bo'sh.");
    }
}
