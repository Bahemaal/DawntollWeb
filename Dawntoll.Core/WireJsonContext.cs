using System.Text.Json.Serialization;

namespace Dawntoll.Core;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SignalEnvelope))]
[JsonSerializable(typeof(ChatPacket))]
[JsonSerializable(typeof(CrewSignal))]
[JsonSerializable(typeof(CrewCheckpoint))]
[JsonSerializable(typeof(CrewPacket))]
internal partial class WireJsonContext : JsonSerializerContext;
