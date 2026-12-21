using System.Text.Json.Serialization;
using PenForLang.Core;

namespace PenForLang.Learner;

/// <summary>Source-generated контекст JSON для DTO модели знаний (R7, ARCHITECTURE.md §2.4).</summary>
[JsonSourceGenerationOptions(
    UseStringEnumConverter = true,
    Converters = [typeof(StyleIdJsonConverter)])]
[JsonSerializable(typeof(AttemptContext))]
[JsonSerializable(typeof(AttemptFacts))]
[JsonSerializable(typeof(CardKind))]
public sealed partial class LearnerJsonContext : JsonSerializerContext;
