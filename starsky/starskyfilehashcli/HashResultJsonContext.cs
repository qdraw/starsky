using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace starskyfilehashcli;

// source generated: reflection based serialization does not work with trimming/AOT
[JsonSourceGenerationOptions(WriteIndented = true,
	PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<HashResult>))]
internal sealed partial class HashResultJsonContext : JsonSerializerContext
{
}
