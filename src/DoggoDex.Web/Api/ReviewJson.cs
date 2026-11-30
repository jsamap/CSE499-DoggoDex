using System.Text.Json;
using System.Text.Json.Serialization;
using DoggoDex.Shared.Models;

namespace DoggoDex.Web.Api;

/// <summary>
/// Reads an enum from either its name (<c>"Business"</c>) or its ordinal (<c>1</c>), and always writes
/// the name. <see cref="ReviewerType"/> and <see cref="ModerationStatus"/> do not carry
/// <c>JsonStringEnumConverter</c> on the shared contract yet (only <c>UserRole</c> does), so this keeps
/// the web client working whichever way Jared serializes them.
/// </summary>
/// <remarks>
/// Still worth asking Jared to add <c>[JsonConverter(typeof(JsonStringEnumConverter))]</c> to both
/// enums: strings are far easier to read in the API's own Swagger examples and in logs.
/// </remarks>
public sealed class TolerantEnumConverter<TEnum> : JsonConverter<TEnum>
    where TEnum : struct, Enum
{
    public override TEnum Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        reader.TokenType switch
        {
            JsonTokenType.String => ParseName(reader.GetString()),
            JsonTokenType.Number => ParseNumber(reader),
            _ => throw new JsonException(
                $"{typeof(TEnum).Name} must be a string or a number, but the payload had {reader.TokenType}.")
        };

    public override void Write(Utf8JsonWriter writer, TEnum value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());

    private static TEnum ParseName(string? text)
    {
        if (Enum.TryParse<TEnum>(text, ignoreCase: true, out var named))
        {
            return named;
        }

        if (long.TryParse(text, out var ordinal))
        {
            return ParseOrdinal(ordinal, text);
        }

        throw new JsonException(
            $"'{text}' is not a valid {typeof(TEnum).Name}. Expected one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
    }

    private static TEnum ParseNumber(Utf8JsonReader reader)
    {
        if (!reader.TryGetInt64(out var ordinal))
        {
            throw new JsonException($"{typeof(TEnum).Name} was a number that is not a whole number.");
        }

        return ParseOrdinal(ordinal, ordinal.ToString());
    }

    private static TEnum ParseOrdinal(long ordinal, string? raw)
    {
        // Enum.ToObject coerces the number to the enum's underlying type (int here), and
        // Enum.IsDefined<TEnum> then validates it — IsDefined(Type, object) would throw for a long.
        var value = (TEnum)Enum.ToObject(typeof(TEnum), ordinal);

        if (Enum.IsDefined(value))
        {
            return value;
        }

        throw new JsonException(
            $"'{raw}' is not a valid {typeof(TEnum).Name}. Expected one of: {string.Join(", ", Enum.GetNames<TEnum>())}.");
    }
}

/// <summary>Serializer settings for every review payload, in one place.</summary>
public static class ReviewJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters =
        {
            new TolerantEnumConverter<ReviewerType>(),
            new TolerantEnumConverter<ModerationStatus>()
        }
    };
}
