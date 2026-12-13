using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;

namespace MedFlow.Application.Common.Mapping;

/// <summary>
/// <see cref="ILinkToEntity{TEntity}"/> bilan bog'langan DTO uchun Entity -> DTO ifodasini
/// (Expression) bir marta quradi va keshlaydi. EF bu ifodani SQL'ga aylantiradi.
/// </summary>
public static class EntityProjection<TEntity, TDto>
    where TEntity : class
    where TDto : ILinkToEntity<TEntity>, new()
{
    public static readonly Expression<Func<TEntity, TDto>> Expression = EntityProjectionBuilder.Build<TEntity, TDto>();

    private static readonly Func<TEntity, TDto> Compiled = Expression.Compile();

    /// <summary>Xotiradagi (allaqachon yuklangan) entity uchun - xuddi shu ifoda.</summary>
    public static TDto Map(TEntity entity) => Compiled(entity);
}

public static class ProjectionExtensions
{
    private static readonly ConcurrentDictionary<(Type Entity, Type Dto), LambdaExpression> Cache = new();

    /// <summary>
    /// <c>query.ProjectTo&lt;GetListBronDto&gt;()</c> - so'rovni DTO'ga proyeksiya qiladi
    /// (SQL'da faqat kerakli ustunlar va JOIN'lar tanlanadi).
    /// </summary>
    public static IQueryable<TDto> ProjectTo<TDto>(this IQueryable source)
    {
        var entityType = source.ElementType;
        var lambda = Cache.GetOrAdd((entityType, typeof(TDto)), key =>
        {
            if (!typeof(ILinkToEntity<>).MakeGenericType(key.Entity).IsAssignableFrom(key.Dto))
            {
                throw new InvalidOperationException(
                    $"{key.Dto.Name} ILinkToEntity<{key.Entity.Name}> ni amalga oshirmagan - {key.Entity.Name} so'rovidan olib bo'lmaydi.");
            }

            var holder = typeof(EntityProjection<,>).MakeGenericType(key.Entity, key.Dto);
            return (LambdaExpression)holder.GetField(nameof(EntityProjection<DummyEntity, DummyDto>.Expression))!.GetValue(null)!;
        });

        var call = Expression.Call(
            typeof(Queryable), nameof(Queryable.Select),
            new[] { entityType, typeof(TDto) },
            source.Expression, Expression.Quote(lambda));

        return source.Provider.CreateQuery<TDto>(call);
    }

    // Faqat nameof uchun.
    private sealed class DummyEntity { }
    private sealed class DummyDto : ILinkToEntity<DummyEntity> { }
}

internal static class EntityProjectionBuilder
{
    public static Expression<Func<TEntity, TDto>> Build<TEntity, TDto>()
        where TEntity : class
        where TDto : ILinkToEntity<TEntity>
    {
        var entity = Expression.Parameter(typeof(TEntity), "e");
        var bindings = new Dictionary<string, MemberBinding>();

        // 1) Alohida config klassda (PerDtoConfig) ForMember bilan yozilganlar ustuvor.
        var ignored = new HashSet<string>();
        foreach (var (name, source) in ReadConfig<TEntity, TDto>())
        {
            if (source is null)
            {
                ignored.Add(name);
                continue;
            }

            var prop = typeof(TDto).GetProperty(name)!;
            var sourceBody = new ParameterReplacer(source.Parameters[0], entity).Visit(source.Body)!;
            bindings[name] = Expression.Bind(prop, sourceBody.Type == prop.PropertyType ? sourceBody : Expression.Convert(sourceBody, prop.PropertyType));
        }

        // 2) Qolganlari - nomi bo'yicha modeldan.
        var unmapped = new List<string>();
        foreach (var prop in typeof(TDto).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!prop.CanWrite || bindings.ContainsKey(prop.Name) || ignored.Contains(prop.Name) || prop.IsDefined(typeof(IgnoreMapAttribute)))
                continue;

            var source = FindSource(entity, prop.Name, prop.PropertyType);
            if (source is null)
            {
                unmapped.Add(prop.Name);
                continue;
            }

            bindings[prop.Name] = Expression.Bind(prop, source);
        }

        if (unmapped.Count > 0)
        {
            throw new InvalidOperationException(
                $"{typeof(TDto).Name}: {string.Join(", ", unmapped)} maydon(lar)i uchun {typeof(TEntity).Name} modelida mos manba topilmadi. " +
                $"PerDtoConfig<{typeof(TDto).Name}, {typeof(TEntity).Name}> da ForMember bilan yozing yoki [IgnoreMap] qo'ying.");
        }

        var body = Expression.MemberInit(Expression.New(typeof(TDto)), bindings.Values);
        return Expression.Lambda<Func<TEntity, TDto>>(body, entity);
    }

    /// <summary>
    /// DTO loyihasidan <see cref="PerDtoConfig{TDto, TEntity}"/> merosxo'rini topadi va uning
    /// AlterReadMapping'ini o'qiydi. Config bo'lmasa - hammasi nomi bo'yicha.
    /// </summary>
    private static IEnumerable<(string Name, LambdaExpression? Source)> ReadConfig<TEntity, TDto>()
        where TEntity : class
        where TDto : ILinkToEntity<TEntity>
    {
        var configTypes = typeof(TDto).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(PerDtoConfig<TDto, TEntity>).IsAssignableFrom(t))
            .ToList();

        if (configTypes.Count == 0)
            return Array.Empty<(string, LambdaExpression?)>();

        if (configTypes.Count > 1)
        {
            throw new InvalidOperationException(
                $"{typeof(TDto).Name} uchun bir nechta config bor: {string.Join(", ", configTypes.Select(t => t.Name))}. Bittasini qoldiring.");
        }

        var config = (PerDtoConfig<TDto, TEntity>)Activator.CreateInstance(configTypes[0])!;
        var mapping = new MappingExpression<TEntity, TDto>();
        config.AlterReadMapping?.Invoke(mapping);

        return mapping.Members.Select(m => (m.Key, m.Value));
    }

    /// <summary>
    /// <paramref name="name"/> uchun manba: avval aynan shu nomli xususiyat, bo'lmasa
    /// navigatsiya nomi + qolgan qism (NurseFullName -> Nurse.FullName), rekursiv.
    /// Navigatsiya null bo'lsa natija default bo'ladi (xotirada NullReference bermasligi uchun).
    /// </summary>
    private static Expression? FindSource(Expression instance, string name, Type targetType)
    {
        var direct = instance.Type.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
        if (direct is not null && TryConvert(Expression.Property(instance, direct), targetType) is { } converted)
            return converted;

        foreach (var nav in instance.Type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                     .Where(p => name.Length > p.Name.Length && name.StartsWith(p.Name, StringComparison.Ordinal))
                     .OrderByDescending(p => p.Name.Length))
        {
            if (nav.PropertyType.IsValueType || nav.PropertyType == typeof(string))
                continue;

            var navAccess = Expression.Property(instance, nav);
            var inner = FindSource(navAccess, name[nav.Name.Length..], targetType);
            if (inner is null)
                continue;

            return Expression.Condition(
                Expression.Equal(navAccess, Expression.Constant(null, nav.PropertyType)),
                Expression.Default(targetType),
                inner);
        }

        return null;
    }

    private static Expression? TryConvert(Expression source, Type targetType)
    {
        if (targetType == source.Type)
            return source;

        if (targetType.IsAssignableFrom(source.Type) && !source.Type.IsValueType)
            return source;

        // int -> int?, decimal -> decimal? va h.k.
        if (Nullable.GetUnderlyingType(targetType) == source.Type)
            return Expression.Convert(source, targetType);

        return null;
    }

    private sealed class ParameterReplacer : ExpressionVisitor
    {
        private readonly ParameterExpression _from;
        private readonly ParameterExpression _to;

        public ParameterReplacer(ParameterExpression from, ParameterExpression to)
        {
            _from = from;
            _to = to;
        }

        protected override Expression VisitParameter(ParameterExpression node)
            => node == _from ? _to : base.VisitParameter(node);
    }
}
