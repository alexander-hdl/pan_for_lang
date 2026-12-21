using System.Text.Json.Serialization;
using PenForLang.Core;
using PenForLang.Lesson.Exercises;
using PenForLang.Lesson.Feedback;

namespace PenForLang.Lesson;

/// <summary>Source-generated контекст JSON для DTO урока (R7, ARCHITECTURE.md §2.4).</summary>
[JsonSourceGenerationOptions(
    UseStringEnumConverter = true,
    PropertyNameCaseInsensitive = true,
    RespectRequiredConstructorParameters = true,
    Converters = [typeof(StyleIdJsonConverter)])]
[JsonSerializable(typeof(TaskSpec))]
[JsonSerializable(typeof(StimulusSpec))]
[JsonSerializable(typeof(ContinueSpec))]
[JsonSerializable(typeof(ScaffoldSpec))]
[JsonSerializable(typeof(ChoiceSpec))]
[JsonSerializable(typeof(ChoiceResponse))]
[JsonSerializable(typeof(TileSpec))]
[JsonSerializable(typeof(TileResponse))]
[JsonSerializable(typeof(SelfAssessSpec))]
[JsonSerializable(typeof(SelfAssessResponse))]
[JsonSerializable(typeof(SelfMarkSpec))]
[JsonSerializable(typeof(SelfMarkResponse))]
[JsonSerializable(typeof(ConfirmSpec))]
[JsonSerializable(typeof(ConfirmResponse))]
[JsonSerializable(typeof(FeedbackPlan))]
[JsonSerializable(typeof(FollowUpAction))]
[JsonSerializable(typeof(LiveCue))]
[JsonSerializable(typeof(CompletionPolicy))]
[JsonSerializable(typeof(ExerciseResult))]
[JsonSerializable(typeof(MemoryParams))]
public sealed partial class LessonJsonContext : JsonSerializerContext;
