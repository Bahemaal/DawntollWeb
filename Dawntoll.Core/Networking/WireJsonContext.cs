using Dawntoll.Core.Multiplayer;
using System.Text.Json.Serialization;

namespace Dawntoll.Core.Networking;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(SignalEnvelope))]
[JsonSerializable(typeof(CrewSignal))]
[JsonSerializable(typeof(CrewCheckpoint))]
[JsonSerializable(typeof(CrewPacket))]
internal partial class WireJsonContext : JsonSerializerContext;
