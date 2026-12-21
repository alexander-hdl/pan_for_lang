using PenForLang.Core;
using PenForLang.Learner;
using PenForLang.Lesson.Exercises;

namespace PenForLang.Lesson.Session;

/// <summary>
/// Планировщик занятия (минимальный срез T1.31, ARCHITECTURE.md §4.2, §4.8): чистая функция от <see cref="PlanningInput"/>.
/// Порядок секций: повторение → новая буква (шаги) → новые слова → диктанты → чтение → фраза → возврат буквы.
/// Детерминирован: случайность только из <see cref="Pcg32"/> по зерну входа, кандидаты перед выбором упорядочены по <see cref="StringComparer.Ordinal"/>.
/// </summary>
/// <remarks>
/// Успешность (METHODOLOGY.md §8.5): «верно» — <see cref="AttemptOutcome.Correct"/> и <see cref="AttemptOutcome.Slow"/>
/// («верно, но медленно» — ответ правильный, медленность отдельно ведёт статусы и уровень опоры, §8.3);
/// <see cref="AttemptOutcome.NotApplicable"/> в окно не входит. Окно — последние <c>successWindow.size</c> оценённых исходов.
/// </remarks>
public sealed class SessionPlanner
{
    private readonly SessionPlanConfig _config;

    /// <summary>Создаёт планировщик с заданными числами.</summary>
    public SessionPlanner(SessionPlanConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _config = config;
    }

    /// <summary>Строит план занятия.</summary>
    public SessionPlan Plan(PlanningInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var notes = new List<PlanNote>();
        PlanKnowledge know = input.Knowledge;
        DateOnly date = input.Date;
        var wordsById = new Dictionary<string, PlanWord>(StringComparer.Ordinal);
        foreach (PlanWord w in input.Words)
        {
            wordsById.TryAdd(w.Id, w);
        }

        // Допуск букв (М §8.4, п. 5): в копию (E37, E21) — статус ≥ «изучается»; в диктант (E16, E39) — ≥ «знакома».
        HashSet<char> copyLetters = LettersWithStatus(know, MasteryStatus.Learning);
        HashSet<char> dictationLetters = LettersWithStatus(know, MasteryStatus.Familiar);

        // --- а) повторение: все просроченные карточки, без потолка (потолок занятия режет новое раньше повторения)
        var review = new List<Draft>();
        var reviewedWords = new HashSet<string>(StringComparer.Ordinal);
        int reviewSkippedLetters = 0;
        IEnumerable<CardState> due = know.Cards
            .Where(c => c.Kind is CardKind.WriteSoundCursive or CardKind.WriteWord or CardKind.RecallMeaningWord && c.IsDue(date))
            .OrderBy(c => c.DueOn)
            .ThenBy(c => c.Item.Value, StringComparer.Ordinal);
        foreach (CardState card in due)
        {
            string[] parts = card.Item.Value.Split('/');
            if (card.Kind == CardKind.WriteSoundCursive)
            {
                string letter = parts[^1];
                know.Letters.TryGetValue(letter, out LetterKnowledge? lk);
                if (lk?.FirstEncounterOn == date)
                {
                    continue;
                }

                SupportLevel level = lk is null || lk.Level == SupportLevel.L0 ? _config.LevelReviewLetterFloor : lk.Level;
                review.Add(new Draft("E04", LetterTarget(letter, input), level, ScenarioMode.Adaptive, TaskOrigin.Plan));
            }
            else
            {
                string id = parts.Length > 1 ? string.Join('/', parts[1..]) : string.Empty;
                if (!wordsById.TryGetValue(id, out PlanWord? word) || (know.IntroducedWords.TryGetValue(id, out DateOnly on) && on == date))
                {
                    continue;
                }

                if (!LettersCovered(word.Text, dictationLetters))
                {
                    reviewSkippedLetters++;
                    continue;
                }

                string code = card.Kind == CardKind.WriteWord ? "E16" : "E39";
                SupportLevel wordLevel = card.Kind == CardKind.WriteWord ? _config.LevelDictation : _config.LevelMeaning;
                review.Add(new Draft(code, WordTarget(word), wordLevel, ScenarioMode.Adaptive, TaskOrigin.Plan));
                reviewedWords.Add(id);
            }
        }

        if (reviewSkippedLetters > 0)
        {
            notes.Add(new PlanNote("plan.skipped.review.letters", reviewSkippedLetters.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        // --- б) нагрузка и новое (М §8.3, §8.5, §14): отдельных заданий повторения больше порога или низкая успешность —
        // не вводятся ни буквы, ни слова; просроченных карточек значения больше порога — не вводятся только слова.
        bool noNewLetters = false;
        bool noNewWords = false;
        if (review.Count > _config.MaxSeparateReviewTasks)
        {
            noNewLetters = true;
            noNewWords = true;
            notes.Add(new PlanNote("plan.noNew.reviewLoad", review.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (IsSuccessLow(know.RecentOutcomes))
        {
            noNewLetters = true;
            noNewWords = true;
            notes.Add(new PlanNote("plan.noNew.lowSuccess", null));
        }

        int overdueMeaning = know.Cards.Count(c => c.Kind == CardKind.RecallMeaningWord && c.IsDue(date));
        if (overdueMeaning > _config.MaxOverdueMeaningCards)
        {
            noNewWords = true;
            notes.Add(new PlanNote("plan.noNew.overdueMeaning", null));
        }

        // --- в) новая буква
        var newLetters = new List<string>();
        if (!noNewLetters)
        {
            foreach (string letter in input.LetterOrder)
            {
                if (newLetters.Count >= _config.NewLettersPerSession)
                {
                    break;
                }

                if (!know.Letters.ContainsKey(letter))
                {
                    newLetters.Add(letter);
                }
            }

            if (newLetters.Count == 0)
            {
                notes.Add(new PlanNote("plan.noNew.lettersExhausted", null));
            }
        }

        var letterSteps = new List<Draft>();
        var returns = new List<Draft>();
        foreach (string letter in newLetters)
        {
            foreach (PlanStep step in _config.NewLetterSteps)
            {
                letterSteps.Add(new Draft(step.ExerciseCode, LetterTarget(letter, input), step.Level, ScenarioMode.FirstEncounter, TaskOrigin.FirstEncounter));
            }

            returns.Add(new Draft(_config.EndReturnLetter.ExerciseCode, LetterTarget(letter, input), _config.EndReturnLetter.Level, ScenarioMode.Adaptive, TaskOrigin.Plan));
        }

        // Буквы этого плана к моменту слов пройдут показ и копию — допускаются в копию.
        foreach (string k in newLetters)
        {
            foreach (char ch in k)
            {
                copyLetters.Add(char.ToLowerInvariant(ch));
            }
        }

        // --- г) новые слова
        var newWords = new List<Draft>();
        var newWordIds = new HashSet<string>(StringComparer.Ordinal);
        if (!noNewWords)
        {
            int introducedWeek = know.IntroducedWords.Values.Count(d => d > date.AddDays(-7));
            int limit = Math.Min(_config.NewWordsPerSession, _config.NewWordsPerWeek - introducedWeek);
            if (limit <= 0)
            {
                notes.Add(new PlanNote("plan.noNew.weekCap", null));
                limit = 0;
            }

            var candidates = new List<PlanWord>();
            int blocked = 0;
            foreach (PlanWord w in wordsById.Values.OrderBy(w => w.Id, StringComparer.Ordinal))
            {
                if (know.IntroducedWords.ContainsKey(w.Id))
                {
                    continue;
                }

                if (!LettersCovered(w.Text, copyLetters))
                {
                    blocked++;
                    continue;
                }

                candidates.Add(w);
            }

            if (blocked > 0)
            {
                notes.Add(new PlanNote("plan.skipped.words.letters", null));
            }

            var rng = new Pcg32(input.Seed, 1);
            for (int i = candidates.Count - 1; i > 0; i--)
            {
                int j = rng.NextInt32(i + 1);
                (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
            }

            var perTheme = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (PlanWord w in candidates)
            {
                if (newWords.Count >= limit)
                {
                    break;
                }

                if (w.Themes.Any(t => perTheme.GetValueOrDefault(t) >= _config.MaxNewPerTheme))
                {
                    continue;
                }

                foreach (string t in w.Themes)
                {
                    perTheme[t] = perTheme.GetValueOrDefault(t) + 1;
                }

                newWords.Add(new Draft("E37", WordTarget(w), _config.LevelNewWord, ScenarioMode.FirstEncounter, TaskOrigin.FirstEncounter));
                newWordIds.Add(w.Id);
            }
        }

        // --- д) диктанты
        var dictations = new List<Draft>();
        IEnumerable<(string Id, DateOnly On)> older = know.IntroducedWords
            .Where(kv => wordsById.TryGetValue(kv.Key, out PlanWord? dw) && kv.Value != date && !reviewedWords.Contains(kv.Key) && !newWordIds.Contains(kv.Key)
                && LettersCovered(dw.Text, dictationLetters))
            .Select(kv => (Id: kv.Key, On: kv.Value))
            .OrderBy(x => x.On)
            .ThenBy(x => x.Id, StringComparer.Ordinal);
        foreach ((string id, _) in older.Take(_config.MaxDictations))
        {
            dictations.Add(new Draft("E16", WordTarget(wordsById[id]), _config.LevelDictation, ScenarioMode.Adaptive, TaskOrigin.Plan));
        }

        // --- е) чтение
        var reads = new List<Draft>();
        List<PlanWord> readable = know.IntroducedWords
            .Where(kv => kv.Value < date && wordsById.TryGetValue(kv.Key, out PlanWord? w) && !string.IsNullOrEmpty(w.Translation))
            .Select(kv => wordsById[kv.Key])
            .OrderBy(w => w.Id, StringComparer.Ordinal)
            .ToList();
        if (readable.Count >= _config.MinWordsForRead)
        {
            var rng = new Pcg32(input.Seed, 2);
            for (int i = 0; i < _config.MaxReadTasks && readable.Count > 0; i++)
            {
                int pick = rng.NextInt32(readable.Count);
                reads.Add(new Draft("E14", WordTarget(readable[pick]), _config.LevelRead, ScenarioMode.Adaptive, TaskOrigin.Plan));
                readable.RemoveAt(pick);
            }
        }
        else if (_config.MaxReadTasks > 0)
        {
            notes.Add(new PlanNote("plan.skipped.read.fewWords", null));
        }

        // --- ж) фраза
        var phrases = new List<Draft>();
        foreach (PlanPhrase p in input.Phrases.OrderBy(p => p.Id, StringComparer.Ordinal))
        {
            if (phrases.Count >= _config.MaxPhrases)
            {
                break;
            }

            if (!know.DonePhrases.Contains(p.Id) && LettersCovered(p.Text, copyLetters))
            {
                phrases.Add(new Draft("E21", new ItemRef(ItemKind.Phrase, p.Id, input.Style), _config.LevelPhrase, ScenarioMode.Adaptive, TaskOrigin.Plan));
            }
        }

        // --- з) потолок: новое режется раньше повторения (М §8.3, §8.5): фраза, чтение, новые слова, блок новой буквы целиком
        // (шаги и возврат вместе), затем диктанты и, в последнюю очередь, повторение; несколько непоместившихся повторений
        // остаются просроченными до следующего занятия — об этом заметка plan.trimmed.review.
        int total = review.Count + letterSteps.Count + newWords.Count + dictations.Count + reads.Count + phrases.Count + returns.Count;
        int trimmed = 0;
        int trimmedReview = 0;
        while (total > _config.MaxTasks)
        {
            List<Draft>? from = phrases.Count > 0 ? phrases : reads.Count > 0 ? reads : newWords.Count > 0 ? newWords : null;
            if (from is not null)
            {
                from.RemoveAt(from.Count - 1);
                total--;
                trimmed++;
                continue;
            }

            if (letterSteps.Count + returns.Count > 0)
            {
                int block = letterSteps.Count + returns.Count;
                letterSteps.Clear();
                returns.Clear();
                total -= block;
                trimmed += block;
                continue;
            }

            if (dictations.Count > 0)
            {
                dictations.RemoveAt(dictations.Count - 1);
            }
            else if (review.Count > 0)
            {
                review.RemoveAt(review.Count - 1);
                trimmedReview++;
            }
            else
            {
                break;
            }

            total--;
            trimmed++;
        }

        if (trimmed > 0)
        {
            notes.Add(new PlanNote("plan.trimmed", trimmed.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (trimmedReview > 0)
        {
            notes.Add(new PlanNote("plan.trimmed.review", trimmedReview.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }

        // --- и) сборка заданий
        var seeds = new Pcg32(input.Seed, 3);
        var tasks = new List<TaskSpec>(total);
        foreach (Draft d in review.Concat(letterSteps).Concat(newWords).Concat(dictations).Concat(reads).Concat(phrases).Concat(returns))
        {
            ulong seed = ((ulong)seeds.NextUInt32() << 32) | seeds.NextUInt32();
            tasks.Add(new TaskSpec
            {
                Id = new TaskId(tasks.Count + 1),
                ExerciseCode = d.Code,
                Target = d.Target,
                Level = d.Level,
                Scenario = d.Mode,
                FeedbackPolicy = PolicyFor(d.Code),
                Handedness = input.Handedness,
                Seed = seed,
                Origin = d.Origin,
                InstantCues = d.Level is SupportLevel.L4 or SupportLevel.L3 or SupportLevel.L2,
            });
        }

        return new SessionPlan(tasks, notes);
    }

    private bool IsSuccessLow(IReadOnlyList<AttemptOutcome> outcomes)
    {
        List<AttemptOutcome> rated = [.. outcomes.Where(o => o != AttemptOutcome.NotApplicable)];
        if (rated.Count < _config.SuccessWindowSize)
        {
            return false;
        }

        int ok = rated.Skip(rated.Count - _config.SuccessWindowSize).Count(o => o is AttemptOutcome.Correct or AttemptOutcome.Slow);
        return (double)ok / _config.SuccessWindowSize < _config.MinSuccess;
    }

    private static bool LettersCovered(string text, HashSet<char> introduced)
    {
        foreach (char ch in text)
        {
            char c = char.ToLowerInvariant(ch);
            if (c is >= 'a' and <= 'z' && !introduced.Contains(c))
            {
                return false;
            }
        }

        return true;
    }

    private static HashSet<char> LettersWithStatus(PlanKnowledge know, MasteryStatus min)
    {
        var set = new HashSet<char>();
        foreach ((string key, LetterKnowledge lk) in know.Letters)
        {
            if (lk.Status < min)
            {
                continue;
            }

            foreach (char ch in key)
            {
                set.Add(char.ToLowerInvariant(ch));
            }
        }

        return set;
    }

    private static ItemRef LetterTarget(string letter, PlanningInput input) => new(ItemKind.Letter, letter, input.Style);

    private static ItemRef WordTarget(PlanWord word) => new(ItemKind.Word, word.Text, null);

    private static FeedbackPolicyKind PolicyFor(string code) => code switch
    {
        "E16" => FeedbackPolicyKind.StopOnly,
        "E37" => FeedbackPolicyKind.None,
        "E39" => FeedbackPolicyKind.RevealAnswer,
        _ => FeedbackPolicyKind.ByStatus,
    };

    private sealed record Draft(string Code, ItemRef Target, SupportLevel Level, ScenarioMode Mode, TaskOrigin Origin);
}
