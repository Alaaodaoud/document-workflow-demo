using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DocFlow.Infrastructure.Persistence;

public sealed class UtcTicksConverter : ValueConverter<DateTimeOffset, long>
{
    public UtcTicksConverter() : base(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero))
    {
    }
}

public sealed class NullableUtcTicksConverter : ValueConverter<DateTimeOffset?, long?>
{
    public NullableUtcTicksConverter()
        : base(v => v == null ? null : v.Value.UtcTicks, v => v == null ? null : new DateTimeOffset(v.Value, TimeSpan.Zero))
    {
    }
}
