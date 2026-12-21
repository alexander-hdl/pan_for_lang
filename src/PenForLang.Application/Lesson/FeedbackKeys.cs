namespace PenForLang.Application.Lesson;

/// <summary>Ключи фраз обратной связи, которые выбирает <see cref="SimpleFeedbackChooser"/> (тексты — в <c>locales</c>). Единственное место этих строк.</summary>
public static class FeedbackKeys
{
    /// <summary>Похвала за верную попытку.</summary>
    public const string Praise = "fb.praise";

    /// <summary>Нейтральная фраза без оценки: «спасибо, дальше» (не распознано, низкая уверенность, сбой).</summary>
    public const string Neutral = "fb.neutral";
}
