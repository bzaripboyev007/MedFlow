namespace MedFlow.Application.MedFlowServis.EnumStatusServices;

public class EnumStatusDto
{
    public int Id { get; set; }
    public string Code { get; set; } = null!;
    public string NameRu { get; set; } = null!;
    public string NameUzCyrl { get; set; } = null!;
    public string NameUz { get; set; } = null!;
    public string NameEn { get; set; } = null!;
}
