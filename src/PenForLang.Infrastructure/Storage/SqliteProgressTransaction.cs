using System.Collections.Immutable;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using PenForLang.Application.Storage;
using PenForLang.Core;
using PenForLang.Learner;

namespace PenForLang.Infrastructure.Storage;

/// <summary>Транзакция SQLite и все репозитории на ней. Не Commit → Dispose откатывает.</summary>
internal sealed class SqliteProgressTransaction : IProgressTransaction, IProfileRepository, ISessionRepository, IAttemptRepository,
    IItemStateRepository, ICardRepository, IPauseRepository
{
    private readonly SqliteConnection _connection;
    private readonly SqliteTransaction _tx;
    private readonly IClock _clock;
    private readonly Action _onClose;
    private readonly Action? _rollbackProbe;
    private bool _done;
    private bool _disposed;

    public SqliteProgressTransaction(SqliteConnection connection, IClock clock, Action onClose, Action? rollbackProbe = null)
    {
        _connection = connection;
        _clock = clock;
        _onClose = onClose;
        _rollbackProbe = rollbackProbe;
        _tx = connection.BeginTransaction();
    }

    public IProfileRepository Profiles => this;

    public ISessionRepository Sessions => this;

    public IAttemptRepository Attempts => this;

    public IItemStateRepository Items => this;

    public ICardRepository Cards => this;

    public IPauseRepository Pauses => this;

    public void Commit()
    {
        _tx.Commit();
        _done = true;
    }

    /// <summary>
    /// Откат без Commit. Не бросает: сбой отката глотается (исходная ошибка вызывающего не маскируется), а колбэк закрытия вызывается всегда —
    /// иначе база навсегда осталась бы «с открытой транзакцией». Если откат не удался, <see cref="SqliteTransaction.Dispose"/> повторяет его сам.
    /// </summary>
    public void Dispose()
    {
        if (_disposed)
        {
            return;   // повторный Dispose не должен «закрыть» чужую, уже открытую следующую транзакцию
        }

        _disposed = true;
        try
        {
            if (!_done)
            {
                _done = true;
                _rollbackProbe?.Invoke();
                _tx.Rollback();
            }
        }
        catch (Exception ex) when (StorageGuard.IsStorageFailure(ex))
        {
            // Откат не удался: SQLite откатит транзакцию при закрытии соединения; здесь важно лишь освободить слот.
        }
        finally
        {
            try
            {
                _tx.Dispose();
            }
            catch (Exception ex) when (StorageGuard.IsStorageFailure(ex))
            {
                // Сбой освобождения глотается по той же причине.
            }
            finally
            {
                _onClose();
            }
        }
    }

    // ---- profiles ----

    long IProfileRepository.Create(NewProfile profile)
    {
        using SqliteCommand c = Cmd("INSERT INTO profiles (display_name, avatar_key, teach_style, print_style, pack_id, created_at) VALUES ($n, $a, $t, $p, $k, $c); SELECT last_insert_rowid()");
        c.Parameters.AddWithValue("$n", profile.DisplayName);
        c.Parameters.AddWithValue("$a", profile.AvatarKey);
        c.Parameters.AddWithValue("$t", profile.TeachStyle);
        c.Parameters.AddWithValue("$p", profile.PrintStyle);
        c.Parameters.AddWithValue("$k", profile.PackId);
        c.Parameters.AddWithValue("$c", SqlFormat.Time(_clock.UtcNow));
        return (long)c.ExecuteScalar()!;
    }

    StoredProfile? IProfileRepository.Get(long profileId)
    {
        using SqliteCommand c = Cmd("SELECT id, display_name, avatar_key, teach_style, print_style, pack_id, created_at FROM profiles WHERE id = $id");
        c.Parameters.AddWithValue("$id", profileId);
        using SqliteDataReader r = c.ExecuteReader();
        return r.Read()
            ? new StoredProfile(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), SqlFormat.ParseTime(r.GetString(6)))
            : null;
    }

    StoredProfile? IProfileRepository.FirstOrDefault()
    {
        using SqliteCommand c = Cmd("SELECT id, display_name, avatar_key, teach_style, print_style, pack_id, created_at FROM profiles ORDER BY id LIMIT 1");
        using SqliteDataReader r = c.ExecuteReader();
        return r.Read()
            ? new StoredProfile(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetString(5), SqlFormat.ParseTime(r.GetString(6)))
            : null;
    }

    // ---- sessions ----

    long ISessionRepository.Start(long profileId, NewSession s)
    {
        using SqliteCommand c = Cmd("INSERT INTO sessions (profile_id, kind, local_date, started_at, planner_version, config_hash, seed, plan_json) VALUES ($p, $k, $d, $s, $v, $h, $seed, $plan); SELECT last_insert_rowid()");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$k", s.Kind);
        c.Parameters.AddWithValue("$d", SqlFormat.Date(s.LocalDate));
        c.Parameters.AddWithValue("$s", SqlFormat.Time(_clock.UtcNow));
        c.Parameters.AddWithValue("$v", s.PlannerVersion);
        c.Parameters.AddWithValue("$h", s.ConfigHash);
        c.Parameters.AddWithValue("$seed", s.Seed);
        c.Parameters.AddWithValue("$plan", s.PlanJson);
        return (long)c.ExecuteScalar()!;
    }

    void ISessionRepository.End(long sessionId, string endReason, int? activeMs)
    {
        using SqliteCommand c = Cmd("UPDATE sessions SET ended_at = $e, end_reason = $r, active_ms = $a WHERE id = $id");
        c.Parameters.AddWithValue("$e", SqlFormat.Time(_clock.UtcNow));
        c.Parameters.AddWithValue("$r", endReason);
        c.Parameters.AddWithValue("$a", (object?)activeMs ?? DBNull.Value);
        c.Parameters.AddWithValue("$id", sessionId);
        if (c.ExecuteNonQuery() != 1)
        {
            throw new StorageException($"Session {sessionId} does not exist.");
        }
    }

    int ISessionRepository.CountOnDate(long profileId, DateOnly date)
    {
        using SqliteCommand c = Cmd("SELECT COUNT(*) FROM sessions WHERE profile_id = $p AND local_date = $d");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$d", SqlFormat.Date(date));
        return Convert.ToInt32(c.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    StoredSession? ISessionRepository.Get(long sessionId)
    {
        using SqliteCommand c = Cmd("SELECT id, profile_id, kind, local_date, started_at, ended_at, end_reason FROM sessions WHERE id = $id");
        c.Parameters.AddWithValue("$id", sessionId);
        using SqliteDataReader r = c.ExecuteReader();
        return r.Read()
            ? new StoredSession(r.GetInt64(0), r.GetInt64(1), r.GetString(2), SqlFormat.ParseDate(r.GetString(3)), SqlFormat.ParseTime(r.GetString(4)),
                r.IsDBNull(5) ? null : SqlFormat.ParseTime(r.GetString(5)), r.IsDBNull(6) ? null : r.GetString(6))
            : null;
    }

    // ---- attempts ----

    private const string AttemptColumns =
        "id, profile_id, session_id, started_at, item_id, card_kind, exercise_code, support_level, letter_context, local_date, latency_ms, duration_ms, " +
        "outcome, axis_selection, axis_execution, implicit, measurement_only, form, process_ok, confidence, hint_used, experiment_json, " +
        "previous_letter, next_letter, chosen_option, gave_up, mode, stop_error, cross_alphabet_substitution, phrase_start, pair, " +
        "all_graphemes_correct, extra_lifts, head_review_interval_days";

    long IAttemptRepository.Insert(long profileId, long sessionId, StoredAttemptRecord attempt)
    {
        AttemptFacts f = attempt.Facts;
        AttemptStatusExtras x = attempt.Extras;
        using SqliteCommand c = Cmd(
            "INSERT INTO attempts (profile_id, session_id, started_at, item_id, card_kind, exercise_code, support_level, letter_context, local_date, latency_ms, duration_ms, " +
            "outcome, axis_selection, axis_execution, implicit, measurement_only, form, process_ok, confidence, hint_used, experiment_json, " +
            "previous_letter, next_letter, chosen_option, gave_up, mode, stop_error, cross_alphabet_substitution, phrase_start, pair, " +
            "all_graphemes_correct, extra_lifts, head_review_interval_days) VALUES " +
            "($profile, $session, $started, $item, $card, $code, $level, $ctx, $date, $latency, $duration, " +
            "$outcome, $sel, $exec, $impl, $meas, $form, $proc, $conf, $hint, $exp, " +
            "$prev, $next, $chosen, $gaveup, $mode, $stop, $subst, $phrase, $pair, $allg, $lifts, $interval); SELECT last_insert_rowid()");
        c.Parameters.AddWithValue("$profile", profileId);
        c.Parameters.AddWithValue("$session", sessionId);
        c.Parameters.AddWithValue("$started", SqlFormat.Time(_clock.UtcNow));
        c.Parameters.AddWithValue("$item", f.Item.Value);
        c.Parameters.AddWithValue("$card", f.Card.ToStorageString());
        c.Parameters.AddWithValue("$code", f.ExerciseCode);
        c.Parameters.AddWithValue("$level", SqlFormat.Enum(f.Level));
        c.Parameters.AddWithValue("$ctx", f.LetterContext is { } lc ? SqlFormat.Enum(lc) : DBNull.Value);
        c.Parameters.AddWithValue("$date", SqlFormat.Date(f.LocalDate));
        c.Parameters.AddWithValue("$latency", (object?)f.LatencyMs ?? DBNull.Value);
        c.Parameters.AddWithValue("$duration", (object?)f.DurationMs ?? DBNull.Value);
        c.Parameters.AddWithValue("$outcome", OutcomeText(f.Outcome));
        c.Parameters.AddWithValue("$sel", SqlFormat.Enum(f.Selection));
        c.Parameters.AddWithValue("$exec", SqlFormat.Enum(f.Execution));
        c.Parameters.AddWithValue("$impl", f.Implicit ? 1 : 0);
        c.Parameters.AddWithValue("$meas", f.MeasurementOnly ? 1 : 0);
        c.Parameters.AddWithValue("$form", (object?)x.Form ?? DBNull.Value);
        c.Parameters.AddWithValue("$proc", f.ProcessOk is { } p ? (p ? 1 : 0) : DBNull.Value);
        c.Parameters.AddWithValue("$conf", SqlFormat.Enum(f.Confidence));
        c.Parameters.AddWithValue("$hint", f.HintUsed ? 1 : 0);
        c.Parameters.AddWithValue("$exp", ExperimentsToJson(f.Experiments) is { } json ? json : DBNull.Value);
        c.Parameters.AddWithValue("$prev", (object?)f.PreviousLetter ?? DBNull.Value);
        c.Parameters.AddWithValue("$next", (object?)f.NextLetter ?? DBNull.Value);
        c.Parameters.AddWithValue("$chosen", (object?)f.ChosenOption ?? DBNull.Value);
        c.Parameters.AddWithValue("$gaveup", f.GaveUp ? 1 : 0);
        c.Parameters.AddWithValue("$mode", SqlFormat.Enum(x.Mode));
        c.Parameters.AddWithValue("$stop", SqlFormat.Enum(x.Stop));
        c.Parameters.AddWithValue("$subst", x.CrossAlphabetSubstitution ? 1 : 0);
        c.Parameters.AddWithValue("$phrase", x.PhraseStart ? 1 : 0);
        c.Parameters.AddWithValue("$pair", (object?)x.Pair ?? DBNull.Value);
        c.Parameters.AddWithValue("$allg", x.AllGraphemesCorrect ? 1 : 0);
        c.Parameters.AddWithValue("$lifts", x.ExtraLifts);
        c.Parameters.AddWithValue("$interval", (object?)x.HeadReviewIntervalDays ?? DBNull.Value);
        return (long)c.ExecuteScalar()!;
    }

    StoredAttempt? IAttemptRepository.Get(long attemptId)
    {
        using SqliteCommand c = Cmd($"SELECT {AttemptColumns} FROM attempts WHERE id = $id");
        c.Parameters.AddWithValue("$id", attemptId);
        using SqliteDataReader r = c.ExecuteReader();
        return r.Read() ? ReadAttempt(r) : null;
    }

    IReadOnlyList<AttemptOutcome> IAttemptRepository.RecentOutcomes(long profileId, int count)
    {
        using SqliteCommand c = Cmd("SELECT outcome FROM attempts WHERE profile_id = $p AND measurement_only = 0 AND outcome <> 'na' ORDER BY id DESC LIMIT $n");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$n", Math.Max(count, 0));
        using SqliteDataReader r = c.ExecuteReader();
        var list = new List<AttemptOutcome>();
        while (r.Read())
        {
            list.Add(ParseOutcome(r.GetString(0)));
        }

        list.Reverse();
        return list;
    }

    IReadOnlyList<StoredAttempt> IAttemptRepository.History(long profileId, ItemId item)
    {
        using SqliteCommand c = Cmd($"SELECT {AttemptColumns} FROM attempts WHERE profile_id = $p AND item_id = $i ORDER BY id");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$i", item.Value);
        using SqliteDataReader r = c.ExecuteReader();
        var list = new List<StoredAttempt>();
        while (r.Read())
        {
            list.Add(ReadAttempt(r));
        }

        return list;
    }

    int IAttemptRepository.Count(long profileId)
    {
        using SqliteCommand c = Cmd("SELECT COUNT(*) FROM attempts WHERE profile_id = $p");
        c.Parameters.AddWithValue("$p", profileId);
        return Convert.ToInt32(c.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static StoredAttempt ReadAttempt(SqliteDataReader r)
    {
        var facts = new AttemptFacts
        {
            Item = new ItemId(r.GetString(4)),
            Card = CardKinds.TryParse(r.GetString(5), out CardKind kind) ? kind : throw new StorageException($"Stored card kind '{r.GetString(5)}' is unknown."),
            ExerciseCode = r.GetString(6),
            Level = SqlFormat.ParseEnum<SupportLevel>(r.GetString(7)),
            LetterContext = r.IsDBNull(8) ? null : SqlFormat.ParseEnum<LetterContext>(r.GetString(8)),
            LocalDate = SqlFormat.ParseDate(r.GetString(9)),
            LatencyMs = r.IsDBNull(10) ? null : r.GetInt32(10),
            DurationMs = r.IsDBNull(11) ? null : r.GetInt32(11),
            Outcome = ParseOutcome(r.GetString(12)),
            Selection = SqlFormat.ParseEnum<AxisOutcome>(r.GetString(13)),
            Execution = SqlFormat.ParseEnum<AxisOutcome>(r.GetString(14)),
            Implicit = r.GetInt32(15) != 0,
            MeasurementOnly = r.GetInt32(16) != 0,
            ProcessOk = r.IsDBNull(18) ? null : r.GetInt32(18) != 0,
            Confidence = SqlFormat.ParseEnum<Confidence>(r.GetString(19)),
            HintUsed = r.GetInt32(20) != 0,
            Experiments = r.IsDBNull(21) ? ExperimentConditions.None : ExperimentsFromJson(r.GetString(21)),
            PreviousLetter = r.IsDBNull(22) ? null : r.GetString(22),
            NextLetter = r.IsDBNull(23) ? null : r.GetString(23),
            ChosenOption = r.IsDBNull(24) ? null : r.GetString(24),
            GaveUp = r.GetInt32(25) != 0,
        };
        var extras = new AttemptStatusExtras
        {
            Mode = SqlFormat.ParseEnum<AttemptMode>(r.GetString(26)),
            Form = r.IsDBNull(17) ? null : r.GetDouble(17),
            Stop = SqlFormat.ParseEnum<StopErrorKind>(r.GetString(27)),
            CrossAlphabetSubstitution = r.GetInt32(28) != 0,
            PhraseStart = r.GetInt32(29) != 0,
            Pair = r.IsDBNull(30) ? null : r.GetString(30),
            AllGraphemesCorrect = r.GetInt32(31) != 0,
            ExtraLifts = r.GetInt32(32),
            HeadReviewIntervalDays = r.IsDBNull(33) ? null : r.GetInt32(33),
        };
        return new StoredAttempt(r.GetInt64(0), r.GetInt64(1), r.IsDBNull(2) ? null : r.GetInt64(2), SqlFormat.ParseTime(r.GetString(3)), new StoredAttemptRecord(facts, extras));
    }

    private static string OutcomeText(AttemptOutcome outcome) => outcome == AttemptOutcome.NotApplicable ? "na" : SqlFormat.Enum(outcome);

    private static AttemptOutcome ParseOutcome(string text) => text == "na" ? AttemptOutcome.NotApplicable : SqlFormat.ParseEnum<AttemptOutcome>(text);

    private static string? ExperimentsToJson(ExperimentConditions e)
    {
        if (e.Ids.IsDefaultOrEmpty && e.Overrides.IsEmpty)
        {
            return null;
        }

        using var stream = new MemoryStream();
        using (var w = new Utf8JsonWriter(stream))
        {
            w.WriteStartObject();
            w.WriteStartArray("ids");
            foreach (string id in e.Ids.IsDefault ? [] : e.Ids)
            {
                w.WriteStringValue(id);
            }

            w.WriteEndArray();
            w.WriteStartObject("overrides");
            foreach ((string key, string value) in e.Overrides.OrderBy(p => p.Key, StringComparer.Ordinal))
            {
                w.WriteString(key, value);
            }

            w.WriteEndObject();
            w.WriteEndObject();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    private static ExperimentConditions ExperimentsFromJson(string json)
    {
        using JsonDocument doc = JsonDocument.Parse(json);
        ImmutableArray<string> ids = [.. doc.RootElement.GetProperty("ids").EnumerateArray().Select(e => e.GetString()!)];
        var overrides = doc.RootElement.GetProperty("overrides").EnumerateObject()
            .ToImmutableDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
        return new ExperimentConditions(ids, overrides);
    }

    // ---- item_state ----

    private const string ItemColumns =
        "item_id, status, support_level, memory_delay_step, good_in_row, process_errors_in_row, first_encounter_on, last_seen, status_changed_at, " +
        "demo_shown, copy_done, history_cutoff_id, last_processed_attempt_id, stable_since_attempt_id";

    ItemProgress? IItemStateRepository.Get(long profileId, ItemId item)
    {
        using SqliteCommand c = Cmd($"SELECT {ItemColumns} FROM item_state WHERE profile_id = $p AND item_id = $i");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$i", item.Value);
        using SqliteDataReader r = c.ExecuteReader();
        return r.Read() ? ReadItem(r) : null;
    }

    private static ItemProgress ReadItem(SqliteDataReader r)
    {
        return new ItemProgress
        {
            Item = new ItemId(r.GetString(0)),
            Status = SqlFormat.ParseEnum<MasteryStatus>(r.GetString(1)),
            Support = new SupportState(SqlFormat.ParseEnum<SupportLevel>(r.GetString(2)), r.GetInt32(3), r.GetInt32(4), r.GetInt32(5)),
            FirstEncounterOn = r.IsDBNull(6) ? null : SqlFormat.ParseDate(r.GetString(6)),
            LastSeen = r.IsDBNull(7) ? null : SqlFormat.ParseDate(r.GetString(7)),
            StatusChangedAt = r.IsDBNull(8) ? null : SqlFormat.ParseTime(r.GetString(8)),
            DemoShown = r.GetInt32(9) != 0,
            CopyDone = r.GetInt32(10) != 0,
            HistoryCutoffId = r.IsDBNull(11) ? null : r.GetInt64(11),
            LastProcessedAttemptId = r.IsDBNull(12) ? null : r.GetInt64(12),
            StableSinceAttemptId = r.IsDBNull(13) ? null : r.GetInt64(13),
        };
    }

    IReadOnlyList<ItemProgress> IItemStateRepository.All(long profileId)
    {
        using SqliteCommand c = Cmd($"SELECT {ItemColumns} FROM item_state WHERE profile_id = $p ORDER BY item_id");
        c.Parameters.AddWithValue("$p", profileId);
        using SqliteDataReader r = c.ExecuteReader();
        var list = new List<ItemProgress>();
        while (r.Read())
        {
            list.Add(ReadItem(r));
        }

        return list;
    }

    void IItemStateRepository.Save(long profileId, ItemProgress p)
    {
        using SqliteCommand c = Cmd(
            "INSERT INTO item_state (profile_id, item_id, status, support_level, memory_delay_step, good_in_row, process_errors_in_row, first_encounter_on, last_seen, " +
            "status_changed_at, demo_shown, copy_done, history_cutoff_id, last_processed_attempt_id, stable_since_attempt_id) VALUES " +
            "($p, $i, $st, $lv, $md, $good, $perr, $first, $seen, $changed, $demo, $copy, $cut, $last, $stable) " +
            "ON CONFLICT (profile_id, item_id) DO UPDATE SET status = excluded.status, support_level = excluded.support_level, memory_delay_step = excluded.memory_delay_step, " +
            "good_in_row = excluded.good_in_row, process_errors_in_row = excluded.process_errors_in_row, first_encounter_on = excluded.first_encounter_on, " +
            "last_seen = excluded.last_seen, status_changed_at = excluded.status_changed_at, demo_shown = excluded.demo_shown, copy_done = excluded.copy_done, " +
            "history_cutoff_id = excluded.history_cutoff_id, last_processed_attempt_id = excluded.last_processed_attempt_id, stable_since_attempt_id = excluded.stable_since_attempt_id");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$i", p.Item.Value);
        c.Parameters.AddWithValue("$st", SqlFormat.Enum(p.Status));
        c.Parameters.AddWithValue("$lv", SqlFormat.Enum(p.Support.Level));
        c.Parameters.AddWithValue("$md", p.Support.MemoryDelayStep);
        c.Parameters.AddWithValue("$good", p.Support.GoodInRow);
        c.Parameters.AddWithValue("$perr", p.Support.ProcessErrorsInRow);
        c.Parameters.AddWithValue("$first", p.FirstEncounterOn is { } f ? SqlFormat.Date(f) : DBNull.Value);
        c.Parameters.AddWithValue("$seen", p.LastSeen is { } s ? SqlFormat.Date(s) : DBNull.Value);
        c.Parameters.AddWithValue("$changed", p.StatusChangedAt is { } ch ? SqlFormat.Time(ch) : DBNull.Value);
        c.Parameters.AddWithValue("$demo", p.DemoShown ? 1 : 0);
        c.Parameters.AddWithValue("$copy", p.CopyDone ? 1 : 0);
        c.Parameters.AddWithValue("$cut", (object?)p.HistoryCutoffId ?? DBNull.Value);
        c.Parameters.AddWithValue("$last", (object?)p.LastProcessedAttemptId ?? DBNull.Value);
        c.Parameters.AddWithValue("$stable", (object?)p.StableSinceAttemptId ?? DBNull.Value);
        c.ExecuteNonQuery();
    }

    // ---- card_state ----

    private const string CardColumns = "item_id, card_kind, box, due_on, trap_boost_active, lapses, last_outcome, last_advanced_on";

    CardState? ICardRepository.Get(long profileId, ItemId item, CardKind kind)
    {
        using SqliteCommand c = Cmd($"SELECT {CardColumns} FROM card_state WHERE profile_id = $p AND item_id = $i AND card_kind = $k");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$i", item.Value);
        c.Parameters.AddWithValue("$k", kind.ToStorageString());
        using SqliteDataReader r = c.ExecuteReader();
        return r.Read() ? ReadCard(r) : null;
    }

    void ICardRepository.Save(long profileId, CardState card)
    {
        using SqliteCommand c = Cmd(
            "INSERT INTO card_state (profile_id, item_id, card_kind, box, due_on, trap_boost_active, lapses, last_outcome, last_advanced_on) " +
            "VALUES ($p, $i, $k, $box, $due, $trap, $lapses, $out, $adv) " +
            "ON CONFLICT (profile_id, item_id, card_kind) DO UPDATE SET box = excluded.box, due_on = excluded.due_on, trap_boost_active = excluded.trap_boost_active, " +
            "lapses = excluded.lapses, last_outcome = excluded.last_outcome, last_advanced_on = excluded.last_advanced_on");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$i", card.Item.Value);
        c.Parameters.AddWithValue("$k", card.Kind.ToStorageString());
        c.Parameters.AddWithValue("$box", card.Box);
        c.Parameters.AddWithValue("$due", SqlFormat.Date(card.DueOn));
        c.Parameters.AddWithValue("$trap", card.TrapBoostActive ? 1 : 0);
        c.Parameters.AddWithValue("$lapses", card.Lapses);
        c.Parameters.AddWithValue("$out", card.LastOutcome is { } o ? OutcomeText(o) : DBNull.Value);
        c.Parameters.AddWithValue("$adv", card.LastAdvancedOn is { } a ? SqlFormat.Date(a) : DBNull.Value);
        c.ExecuteNonQuery();
    }

    IReadOnlyList<CardState> ICardRepository.Due(long profileId, DateOnly date)
    {
        using SqliteCommand c = Cmd($"SELECT {CardColumns} FROM card_state WHERE profile_id = $p AND due_on <= $d ORDER BY due_on, item_id, card_kind");
        c.Parameters.AddWithValue("$p", profileId);
        c.Parameters.AddWithValue("$d", SqlFormat.Date(date));
        using SqliteDataReader r = c.ExecuteReader();
        var list = new List<CardState>();
        while (r.Read())
        {
            list.Add(ReadCard(r));
        }

        return list;
    }

    IReadOnlyList<CardState> ICardRepository.All(long profileId)
    {
        using SqliteCommand c = Cmd($"SELECT {CardColumns} FROM card_state WHERE profile_id = $p ORDER BY item_id, card_kind");
        c.Parameters.AddWithValue("$p", profileId);
        using SqliteDataReader r = c.ExecuteReader();
        var list = new List<CardState>();
        while (r.Read())
        {
            list.Add(ReadCard(r));
        }

        return list;
    }

    private static CardState ReadCard(SqliteDataReader r) => new(
        new ItemId(r.GetString(0)),
        CardKinds.TryParse(r.GetString(1), out CardKind kind) ? kind : throw new StorageException($"Stored card kind '{r.GetString(1)}' is unknown."),
        r.GetInt32(2),
        SqlFormat.ParseDate(r.GetString(3)),
        r.GetInt32(4) != 0,
        r.GetInt32(5),
        r.IsDBNull(6) ? null : ParseOutcome(r.GetString(6)),
        r.IsDBNull(7) ? null : SqlFormat.ParseDate(r.GetString(7)));

    // ---- pause_stats ----

    PauseLedger IPauseRepository.Load(long profileId, PauseLedgerConfig config)
    {
        PauseLedger ledger = PauseLedger.Create(config);
        using SqliteCommand c = Cmd("SELECT exercise_kind, samples_json FROM pause_stats WHERE profile_id = $p");
        c.Parameters.AddWithValue("$p", profileId);
        using SqliteDataReader r = c.ExecuteReader();
        while (r.Read())
        {
            PauseKind kind = SqlFormat.ParseEnum<PauseKind>(r.GetString(0));
            int[] samples = JsonSerializer.Deserialize<int[]>(r.GetString(1)) ?? [];
            ledger = ledger.Restore(kind, samples);
        }

        return ledger;
    }

    void IPauseRepository.Save(long profileId, PauseLedger ledger, DateOnly updatedOn)
    {
        foreach (PauseKind kind in Enum.GetValues<PauseKind>())
        {
            var samples = ledger.Samples(kind);
            string name = SqlFormat.Enum(kind);
            if (samples.IsEmpty)
            {
                using SqliteCommand delete = Cmd("DELETE FROM pause_stats WHERE profile_id = $p AND exercise_kind = $k");
                delete.Parameters.AddWithValue("$p", profileId);
                delete.Parameters.AddWithValue("$k", name);
                delete.ExecuteNonQuery();
                continue;
            }

            using SqliteCommand c = Cmd(
                "INSERT INTO pause_stats (profile_id, exercise_kind, median_pause_ms, samples, updated_on, samples_json) VALUES ($p, $k, $m, $n, $u, $j) " +
                "ON CONFLICT (profile_id, exercise_kind) DO UPDATE SET median_pause_ms = excluded.median_pause_ms, samples = excluded.samples, " +
                "updated_on = excluded.updated_on, samples_json = excluded.samples_json");
            c.Parameters.AddWithValue("$p", profileId);
            c.Parameters.AddWithValue("$k", name);
            c.Parameters.AddWithValue("$m", ledger.Summary(kind).Median!.Value.TotalMilliseconds);
            c.Parameters.AddWithValue("$n", samples.Length);
            c.Parameters.AddWithValue("$u", SqlFormat.Date(updatedOn));
            c.Parameters.AddWithValue("$j", JsonSerializer.Serialize(samples.ToArray()));
            c.ExecuteNonQuery();
        }
    }

    private SqliteCommand Cmd(string sql)
    {
        SqliteCommand command = _connection.CreateCommand();
        command.Transaction = _tx;
        command.CommandText = sql;
        return command;
    }
}
