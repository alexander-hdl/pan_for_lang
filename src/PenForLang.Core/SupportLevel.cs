namespace PenForLang.Core;

/// <summary>Уровень опоры (METHODOLOGY.md §4.1; ARCHITECTURE.md §2.2 — тип живёт в Core).</summary>
public enum SupportLevel
{
    /// <summary>L4: демонстрация и обводка — анимация, нумерованные стрелки, эталон под пером.</summary>
    L4,

    /// <summary>L3: копия — эталон над строкой, стрелки и точка старта на эталоне.</summary>
    L3,

    /// <summary>L2: на строке видна только точка старта.</summary>
    L2,

    /// <summary>L1: эталон показан и скрыт, пишем по памяти.</summary>
    L1,

    /// <summary>L0: звук, эталона нет.</summary>
    L0,
}
