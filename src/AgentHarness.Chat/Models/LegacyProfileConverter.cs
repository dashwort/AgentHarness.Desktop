using System.Text.Json;
using System.Text.Json.Serialization;
using AgentHarness.Adapters.Security;

namespace AgentHarness.Chat.Models;

/// <summary>Reads legacy chat access values conservatively and writes current names.</summary>
public sealed class LegacyProfileConverter : JsonConverter<Profile>
{
    /// <inheritdoc />
    public override Profile Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int number))
        {
            var mode = number switch
            {
                0 or 1 or 3 => Profile.ReadOnly,
                2 => Profile.FullAccess,
                4 => Profile.Project,
                _ => throw new JsonException("Unknown legacy access.")
            };

            return mode;
        }

        if (reader.TokenType == JsonTokenType.String)
        {
            var mode = reader.GetString() switch
            {
                "Ask" or "Workspace" or "ReadOnly" => Profile.ReadOnly,
                "Trusted" or "FullAccess" => Profile.FullAccess,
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
