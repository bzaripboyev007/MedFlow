#nullable enable
using MedFlow.Application.MedFlowServis.MedicineQaServices;

namespace MedFlow.Application.Common.Interfaces;

/// <summary>Dori yo'riqnomalari manbai. Hozir - loyiha ichidagi JSON fayllar, keyin baza bo'lishi mumkin.</summary>
public interface ILeafletSource
{
    IReadOnlyList<Leaflet> Leaflets { get; }

    /// <summary>O'zbekcha so'z o'zagi -> yo'riqnomadagi inglizcha atamalar.</summary>
    IReadOnlyList<GlossaryEntry> Glossary { get; }
}
