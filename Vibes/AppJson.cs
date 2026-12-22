using System.Text.Json.Serialization;

namespace Vibes;

[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppConfig))]
[JsonSerializable(typeof(Credentials))]
[JsonSerializable(typeof(RequestStats))]
public partial class AppJson : JsonSerializerContext;
