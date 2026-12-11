using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgendaClinic.Api.Serialization;

/// <summary>
/// Reads request dates as clinic local time (ADR-003). A value with an offset or <c>Z</c>
/// (for example a browser <see cref="DateTimeKind.Local"/> date) is converted to the clinics'
/// time zone instead of the server's, which is UTC in containers and Azure. A value without an
/// offset is already clinic time and is kept as is.
/// </summary>
public sealed class ClinicDateTimeJsonConverter(TimeZoneInfo clinicTimeZone) : JsonConverter<DateTime>
{
    /// <inheritdoc />
    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var text = reader.GetString();
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var value))
        {
            throw new JsonException($"'{text}' is not a valid date.");
        }

        if (value.Kind == DateTimeKind.Unspecified)
        {
            return value;
        }

        var instant = DateTimeOffset.Parse(text!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal);
        return DateTime.SpecifyKind(TimeZoneInfo.ConvertTime(instant, clinicTimeZone).DateTime, DateTimeKind.Unspecified);
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value);
}
