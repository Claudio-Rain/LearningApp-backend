using System.Text.Json;
using System.Text.Json.Serialization;

namespace API.Json;

// Since .NET 10 a JSON null deserializes to a JsonDocument holding null, which
// would be stored as jsonb 'null' and sent back as "field": null. This converter
// leaves null handling to the serializer (HandleNull is false), so a JSON null
// becomes a C# null: SQL NULL in the database, and left out of responses.
public class JsonDocumentConverter : JsonConverter<JsonDocument>
{
    public override JsonDocument Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonDocument.ParseValue(ref reader);

    public override void Write(Utf8JsonWriter writer, JsonDocument value, JsonSerializerOptions options) =>
        value.WriteTo(writer);
}
