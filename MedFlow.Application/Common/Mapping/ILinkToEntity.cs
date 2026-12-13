namespace MedFlow.Application.Common.Mapping;

/// <summary>
/// DTO qaysi entity'dan (modeldan) olinishini bildiradi - GenericServices'dagi ILinkToEntity kabi.
/// Bog'langan DTO'ni so'rovda <c>query.ProjectTo&lt;TDto&gt;()</c> bilan olish mumkin:
/// <list type="bullet">
/// <item>nomi va turi bir xil maydonlar avtomatik olinadi (Id, FullName, ...);</item>
/// <item>navigatsiya nomi + maydon nomi ham avtomatik: <c>NurseFullName</c> -> <c>Nurse.FullName</c>;</item>
/// <item>qolganlari alohida config klassda: <c>PerDtoConfig&lt;TDto, TEntity&gt;</c> ichida <c>ForMember(...)</c>;</item>
/// <item>modeldan olinmaydigan maydon <see cref="IgnoreMapAttribute"/> bilan belgilanadi.</item>
/// </list>
/// Mos manbasi topilmagan maydon bo'lsa, birinchi ishlatishdayoq xato beriladi (jim null qolmaydi).
/// </summary>
public interface ILinkToEntity<TEntity> where TEntity : class
{
}

/// <summary>Bu maydon modeldan olinmaydi - servis o'zi to'ldiradi.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class IgnoreMapAttribute : Attribute
{
}
