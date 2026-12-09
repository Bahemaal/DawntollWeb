using System.Text.Json.Serialization;

namespace Dawntoll.Core;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(SignalEnvelope))]
[JsonSerializable(typeof(ChatPacket))]
internal partial class WireJsonContext : JsonSerializerContext;
