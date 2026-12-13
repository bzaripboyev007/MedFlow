using System.Linq.Expressions;

namespace MedFlow.Application.Common.Mapping;

/// <summary>
/// DTO uchun alohida mapping sozlamasi - GenericServices'dagi PerDtoConfig kabi, lekin AutoMapper'siz.
/// DTO bilan bir loyihada (assembly'da) turgan merosxo'r klass avtomatik topiladi:
/// <code>
/// public class BookingDtoConfig : PerDtoConfig&lt;GetListBronDto, Booking&gt;
/// {
///     public override Action&lt;IMappingExpression&lt;Booking, GetListBronDto&gt;&gt; AlterReadMapping =>
///         cfg => cfg
///             .ForMember(x => x.NurseName, x => x.MapFrom(ent => ent.Nurse.FullName));
/// }
/// </code>
/// ForMember'da yozilmagan maydonlar nomi bo'yicha modeldan olinadi (ILinkToEntity).
/// </summary>
public abstract class PerDtoConfig<TDto, TEntity>
    where TDto : ILinkToEntity<TEntity>
    where TEntity : class
{
    public virtual Action<IMappingExpression<TEntity, TDto>>? AlterReadMapping => null;
}

public interface IMappingExpression<TEntity, TDto>
{
    /// <summary>DTO maydoni <paramref name="destination"/> qayerdan olinishini belgilaydi.</summary>
    IMappingExpression<TEntity, TDto> ForMember<TMember>(
        Expression<Func<TDto, TMember>> destination,
        Action<IMemberOptions<TEntity>> options);
}

public interface IMemberOptions<TEntity>
{
    /// <summary>Maydon qiymati - modeldan ifoda (EF uni SQL'ga aylantiradi).</summary>
    void MapFrom<TResult>(Expression<Func<TEntity, TResult>> source);

    /// <summary>Maydon modeldan olinmaydi - servis o'zi to'ldiradi.</summary>
    void Ignore();
}

internal sealed class MappingExpression<TEntity, TDto> : IMappingExpression<TEntity, TDto>
{
    /// <summary>Maydon nomi -> manba ifodasi (null - Ignore).</summary>
    public Dictionary<string, LambdaExpression?> Members { get; } = new();

    public IMappingExpression<TEntity, TDto> ForMember<TMember>(
        Expression<Func<TDto, TMember>> destination,
        Action<IMemberOptions<TEntity>> options)
    {
        if (destination.Body is not MemberExpression { Member: var member } || member.DeclaringType is null)
        {
            throw new ArgumentException($"ForMember: '{destination}' - faqat DTO maydoni ko'rsatilishi mumkin (x => x.Maydon).");
        }

        var memberOptions = new MemberOptions();
        options(memberOptions);

        if (!memberOptions.Configured)
        {
            throw new InvalidOperationException($"{typeof(TDto).Name}.{member.Name}: ForMember ichida MapFrom(...) yoki Ignore() chaqirilmagan.");
        }

        Members[member.Name] = memberOptions.Source;
        return this;
    }

    private sealed class MemberOptions : IMemberOptions<TEntity>
    {
        public LambdaExpression? Source { get; private set; }
        public bool Configured { get; private set; }

        public void MapFrom<TResult>(Expression<Func<TEntity, TResult>> source)
        {
            Source = source;
            Configured = true;
        }

        public void Ignore()
        {
            Source = null;
            Configured = true;
        }
    }
}
