#nullable enable
using System.Text.RegularExpressions;
using MedFlow.Application.Common;
using MedFlow.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using StatusGeneric;

namespace MedFlow.Application.MedFlowServis.MedicineQaServices.Concrete;

public class MedicineQaService : StatusGenericHandler, IMedicineQaService
{
    private readonly IUnitOfWork _uow;
    private readonly ILeafletSource _source;
    private readonly LeafletAnswerer _answerer;
    private readonly MedicineQaOptions _options;
    private readonly ILogger<MedicineQaService> _logger;

    public MedicineQaService(IUnitOfWork uow, ILeafletSource source, LeafletAnswerer answerer,
        IOptions<MedicineQaOptions> options, ILogger<MedicineQaService> logger)
    {
        _uow = uow;
        _source = source;
        _answerer = answerer;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<MedicineAnswerDto?> AskAsync(AskMedicineRequest request, CancellationToken ct = default)
    {
        if (!_options.Enabled)
        {
            AddError("Dori bo'yicha savol-javob o'chirilgan (MedicineQa:Enabled).");
            return null;
        }

        // Telefon, pasport, karta raqami modelga ketmasin: savolga bemor ma'lumoti kerak emas
        if (Regex.IsMatch(request.Question, @"\d(?:[\s\-()]*\d){6,}"))
        {
            AddError("Savolda telefon yoki hujjat raqami bor ko'rinadi. Bemor ma'lumotisiz qayta yozing.");
            return null;
        }

        var medicine = await _uow.Medicines.Query()
            .Where(m => m.Id == request.MedicineId)
            .Select(m => new { m.Name, m.Unit, m.ActiveIngredient })
            .FirstOrDefaultAsync(ct);
        if (medicine is null)
        {
            AddError("Dori topilmadi.");
            return null;
        }

        var (leaflet, error) = LeafletMatcher.Find(_source.Leaflets, medicine.Name, medicine.Unit, medicine.ActiveIngredient);
        if (leaflet is null)
        {
            AddError(error!);
            return null;
        }

        MedicineAnswer answer;
        try
        {
            answer = await _answerer.AnswerAsync(leaflet, request.Question.Trim(), ct);
        }
        catch (AiModelException ex)
        {
            _logger.LogWarning(ex, "AI modeli javob bermadi");
            AddError("AI modeli javob bermadi. Model ishlayotganini va MedicineQa sozlamalarini tekshiring.");
            return null;
        }

        return new MedicineAnswerDto
        {
            Kind = answer.Kind,
            Answer = answer.Text,
            Quotes = answer.Quotes.ToList(),
            MedicineName = medicine.Name,
            LeafletTitle = leaflet.Title,
            LeafletRevised = leaflet.Revised,
            SourceUrl = leaflet.SourceUrl,
            Warning = $"Sinov namunasi. Yo'riqnoma AQSh bozoridagi {leaflet.StrengthMg} mg tabletkaniki, sizdagi preparatniki farq qilishi mumkin. "
                      + "Qarorni shifokor yoki farmatsevt qabul qiladi."
        };
    }
}
