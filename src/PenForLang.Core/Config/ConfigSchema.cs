using System.Collections.Frozen;
using System.Globalization;

namespace PenForLang.Core.Config;

/// <summary>
/// Известные ключи новых файлов конфигурации и их типы: основа проверок «неизвестный ключ» и «неверный тип». Здесь только
/// пути и типы, числа — в <c>content/config</c>. Для <c>scoring.json</c> и <c>lesson.json</c> (V0) схема не ведётся (<see cref="IsLegacy"/>):
/// валидатор проверяет у них только владение ключами, а переопределениям — совпадение вида значения с текущим. Строго
/// <c>scoring.json</c> проверяет <c>ScoringConfigLoader</c> (его вызывает <c>pfl validate-config</c>); <c>lesson.json</c> читает
/// <c>LessonConfig</c> в приложении, в <c>validate-config</c> он не подключён.
/// </summary>
public static class ConfigSchema
{
    // Формат: файл, путь, тип (num int bool str nums ints strs objs). Заготовки (feedback, guides, ...) ключей пока не имеют.
    private const string Table = """
        thresholds processErrorsHard bool
        thresholds formForCorrect.learning num
        thresholds formForCorrect.familiar num
        thresholds formForCorrect.mastered num
        thresholds formForCorrect.stable num
        thresholds formForCorrect.sprint num
        thresholds formForCorrect.capital num
        thresholds slowBand num
        thresholds latencyMs.letter int
        thresholds latencyMs.word int
        thresholds pauseInsideWordMs int
        thresholds completion.word.tEndMinMs int
        thresholds completion.word.tEndMedianFactor num
        thresholds completion.word.tEndMaxMs int
        thresholds completion.word.minProgress num
        thresholds completion.word.requireRightOfEnd bool
        thresholds completion.word.askAfterMs int
        thresholds completion.letter.tEndMinMs int
        thresholds completion.letter.tEndMedianFactor num
        thresholds completion.letter.tEndMaxMs int
        thresholds completion.letter.minProgress num
        thresholds completion.letter.requireRightOfEnd bool
        thresholds completion.letter.askAfterMs int
        thresholds completion.pauseStatsMinSamples int
        thresholds completion.pauseStatsWindowSamples int
        thresholds ovalClosedGap num
        thresholds support.downAfterCorrectInRow int
        thresholds support.upAfterProcessErrorsInRow int
        thresholds support.maxDownStepsPerSession int
        thresholds support.memoryDelaysMs ints
        thresholds successWindow.size int
        thresholds successWindow.easeBelow num
        thresholds successWindow.hardenAbove num
        thresholds successWindow.clustersFrom num
        thresholds trapIntervalMultiplier.factor num
        thresholds trapIntervalMultiplier.untilBox int
        thresholds loadAndNew.maxSeparateReviewTasks int
        thresholds loadAndNew.maxDeferredWords int
        thresholds loadAndNew.minSuccess20 num
        thresholds loadAndNew.maxOverdueMeaningCards int
        thresholds activeWords.max int
        thresholds activeWords.refillIfDeferredAtMost int
        thresholds activeWords.newPerSessionMax int
        thresholds newPerSession.letters int
        thresholds newPerSession.lettersIfFriend int
        thresholds newPerSession.digraphPlusCapital bool
        thresholds newPerSession.capitalsSameGroup int
        thresholds newPerSession.joinFamilies int
        thresholds xscriptAlarm.rate num
        thresholds xscriptAlarm.minOccurrences int
        thresholds xscriptAlarm.afterDays int
        thresholds vowelAlarm.rate num
        thresholds vowelAlarm.afterNominalWeek int
        thresholds fatigue.window int
        thresholds fatigue.formDropNormalized num
        thresholds fatigue.latencyRise num
        thresholds session.ceilingMin int
        thresholds session.writingPauseEveryMin ints
        thresholds slant.left.allowFromVertical bool
        thresholds slant.left.backhandToleranceDeg num
        learner status.familiar.correctFromMemory int
        learner status.mastered.correctFromMemory int
        learner status.mastered.distinctDays int
        learner status.mastered.minForm num
        learner status.mastered.requiresDictation bool
        learner status.stable.headMinBox int
        learner status.stable.headMinIntervalDays int
        learner status.stable.cleanLastN int
        learner status.stable.minContexts int
        learner status.automated.sprintsInRow int
        learner status.automated.minForm num
        learner status.capital.isolatedCorrect int
        learner status.capital.distinctDays int
        learner status.capital.phraseStartUses int
        learner status.capital.processWindow int
        learner status.capital.processShare num
        learner status.capital.minForm num
        learner status.joinFamily.correctInstances int
        learner status.joinFamily.distinctPairs int
        learner status.joinFamily.distinctDays int
        learner status.joinFamily.jf9.correctInstances int
        learner status.joinFamily.jf9.distinctPairs int
        learner status.word.correctDictations int
        learner status.word.distinctDays int
        learner status.word.extraLiftsAllowed int
        learner status.word.leaveActiveAtBox int
        learner status.word.meaningBox int
        learner status.demote.masteredToFamiliarStopErrorsInRow int
        learner implicitCredit.dictationAxes strs
        learner implicitCredit.copyAxes strs
        learner implicitCredit.onlyIfDue bool
        learner implicitCredit.maxAdvancesPerDay int
        learner implicitCredit.paperChangesBoxes bool
        learner implicitCredit.meaningRecall.axes strs
        learner implicitCredit.meaningRecall.alsoCredits str
        learner implicitCredit.encounterCopy.axes strs
        learner leitner.box0.requeueAfterTasks ints
        learner leitner.box0.alsoAtSessionEnd bool
        learner leitner.box1 str
        learner leitner.intervalsDays.2 int
        learner leitner.intervalsDays.3 int
        learner leitner.intervalsDays.4 int
        learner leitner.intervalsDays.5 int
        learner leitner.intervalsDays.6 int
        learner leitner.meaningExtraIntervalsDays.7 int
        learner leitner.meaningExtraIntervalsDays.8 int
        learner leitner.lapseBox.default int
        learner leitner.lapseBox.fromBoxAtLeast int
        learner leitner.lapseBox.toBox int
        learner leitner.meaningLapseBox.default int
        learner leitner.meaningLapseBox.fromBoxAtLeast int
        learner leitner.meaningLapseBox.toBox int
        learner vocab.newPerWeekMax int
        learner vocab.newPerSessionInC3 int
        learner vocab.maxNewPerTheme int
        learner vocab.minTasksBetweenE37AndE38 int
        learner vocab.e38Options ints
        learner vocab.stage2HintLetters ints
        learner vocab.correctGraphemeShare num
        learner vocab.requeueAfterTasks ints
        learner vocab.meaningErrorsToMnemonic int
        learner vocab.soundCard.afterErrorsInRow int
        learner vocab.dictationSlots int
        learner vocab.dictationPictureSlotsMax int
        learner vocab.minContextsForMastery int
        learner vocab.miniSessionMinutes int
        learner vocab.delayedCheck.weeks ints
        learner vocab.delayedCheck.recentWords int
        learner vocab.delayedCheck.recentAgeWeeks ints
        learner vocab.delayedCheck.olderWords int
        learner vocab.delayedCheck.olderAgeWeeks int
        learner vocab.voices.encounter str
        learner vocab.voices.dictation str
        learner vocab.voices.soundDiscrimination str
        learner repairCycle.triggerSessionsWithProcessError int
        learner repairCycle.speedCheckAfterDays int
        learner repairCycle.flagAfterCycles int
        learner repairCycle.slowCorrectInRow int
        learner repairCycle.maxSlotsPerCycle int
        learner idealLearnerCheck.masteredWithinSessions int
        learner idealLearnerCheck.block1WithinSessions int
        course nominalWeeks int
        course extensionUntilWeek int
        course maxLeadWeeks int
        course blockGate.allLettersAtLeast str
        course blockGate.masteredShareOfIntroducedSessionsAgo.share num
        course blockGate.masteredShareOfIntroducedSessionsAgo.sessionsAgo int
        course blockGate.cvcReading num
        course blockGate.dictationGraphemeScoreLast10 num
        course blockGate.newJoinFamiliesAtLeast str
        course blockGate.softAfterNominalWeeks int
        course blockGate.softPace.newLetterEverySessions int
        course blockGate.softPace.reviewMultiplier int
        course capitals.startOnGatePassed str
        course capitals.groupMasteredShare num
        course capitals.maxWeeksPerGroup num
        course capitals.reducedTrack.ifGateNotPassedByNominalWeek int
        course capitals.reducedTrack.required strs
        course capitals.reducedTrack.plusNameInitial bool
        course finalCheck.sessions int
        course finalCheck.minWeeksAfterLastCapitalIntroduced int
        course finalCheck.notBeforeNominalWeek int
        course finalCheck.retestAfterDays ints
        scheduler plan.maxTasks int
        scheduler plan.newLetterSteps strs
        scheduler plan.endReturnLetter str
        scheduler plan.maxDictations int
        scheduler plan.maxReadTasks int
        scheduler plan.minWordsForRead int
        scheduler plan.maxPhrases int
        scheduler plan.maxRequeuesPerItem int
        scheduler plan.levels.E37 str
        scheduler plan.levels.E21 str
        scheduler plan.levels.E16 str
        scheduler plan.levels.E39 str
        scheduler plan.levels.E14 str
        scheduler plan.levels.E04 str
        scheduler taskDurationsSec.E37 int
        scheduler taskDurationsSec.E38 int
        scheduler taskDurationsSec.E39 int
        scheduler taskDurationsSec.E40 int
        scheduler blockReplacements.block3.copyInE37.replaces str
        scheduler blockReplacements.block3.e38.replacesPartOf str
        scheduler blockReplacements.block4.e39.replaces str
        scheduler blockReplacements.block4.e39.maxWordsKey str
        storage busyTimeoutMs int
        storage backupsKeep int
        assets images.extensions strs
        assets images.minSidePx int
        assets images.warnSidePx int
        assets images.maxPerWord int
        assets audio.extensions strs
        assets audio.voicesMax int
        assets audio.minDurationMs int
        assets audio.maxDurationMs.word int
        assets audio.maxDurationMs.sound int
        assets audio.maxDurationMs.phrase int
        assets minimum.wordVoice str
        errors codes objs
        experiments conditions objs
        experiments assignments objs
        """;

    private static readonly FrozenDictionary<string, ConfigValueType> Keys = Parse();

    /// <summary>Файлы каталога <c>config</c> без расширения (в порядке таблицы §3.6; <c>lesson</c> — файл V0, в таблице его нет).</summary>
    public static IReadOnlyList<string> Files { get; } =
    [
        "thresholds", "learner", "course", "scheduler", "scoring", "errors", "feedback", "guides",
        "alerts", "recommendations", "achievements", "storage", "assets", "experiments", "lesson",
    ];

    /// <summary>Файлы кода V0, формат которых проверяют собственные загрузчики (схема ключей здесь не ведётся).</summary>
    public static bool IsLegacy(string file) => file is "scoring" or "lesson";

    /// <summary>Все известные ключи (путь с префиксом файла отдельно): пары (файл, путь, тип).</summary>
    public static IEnumerable<(string File, string Path, ConfigValueType Type)> Entries =>
        Keys.Select(kv =>
        {
            int cut = kv.Key.IndexOf(' ', StringComparison.Ordinal);
            return (kv.Key[..cut], kv.Key[(cut + 1)..], kv.Value);
        });

    /// <summary>Тип ключа или <c>null</c>, если ключ в файле не известен.</summary>
    public static ConfigValueType? Find(string file, string path) =>
        Keys.TryGetValue(file + " " + path, out ConfigValueType type) ? type : null;

    private static FrozenDictionary<string, ConfigValueType> Parse()
    {
        var map = new Dictionary<string, ConfigValueType>(StringComparer.Ordinal);
        foreach (string line in Table.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string[] parts = line.Split(' ');
            ConfigValueType type = parts[2] switch
            {
                "num" => ConfigValueType.Number,
                "int" => ConfigValueType.WholeNumber,
                "bool" => ConfigValueType.Boolean,
                "str" => ConfigValueType.Text,
                "nums" => ConfigValueType.NumberArray,
                "ints" => ConfigValueType.IntegerArray,
                "strs" => ConfigValueType.StringArray,
                "objs" => ConfigValueType.ObjectArray,
                _ => throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"Bad schema line '{line}'.")),
            };
            map.Add(parts[0] + " " + parts[1], type);
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
