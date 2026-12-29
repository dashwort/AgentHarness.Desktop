using AgentHarness.Domain;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentHarness.StudioAdapters.Persistence;

/// <summary>Accepts only the three named access levels.</summary>
internal sealed class ProfileConverter : JsonConverter<Profile>
{
    /// <inheritdoc />
    public override Profile Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var mode = reader.GetString() switch
            {
                "ReadOnly" => Profile.ReadOnly,
                "FullAccess" => Profile.FullAccess,
                "Project" => Profile.Project,
                _ => throw new JsonException("Unknown access.")
            };

            return mode;
        }

        throw new JsonException("Invalid access.");
    }

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, Profile value, JsonSerializerOptions options)
    {
        writer.WriteStringValue(value.ToString());
    }
}
