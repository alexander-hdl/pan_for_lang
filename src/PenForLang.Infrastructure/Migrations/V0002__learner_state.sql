-- V0002__learner_state: состояние Learner, которого нет в §3.5 (схема писалась до T1.20–T1.22). Только ADD COLUMN: данные V0001 целы.

-- Опора и граница истории статуса (StatusRules, SupportState).
ALTER TABLE item_state ADD COLUMN good_in_row INTEGER NOT NULL DEFAULT 0;
ALTER TABLE item_state ADD COLUMN process_errors_in_row INTEGER NOT NULL DEFAULT 0;
ALTER TABLE item_state ADD COLUMN demo_shown INTEGER NOT NULL DEFAULT 0;
ALTER TABLE item_state ADD COLUMN copy_done INTEGER NOT NULL DEFAULT 0;
ALTER TABLE item_state ADD COLUMN history_cutoff_id INTEGER;
ALTER TABLE item_state ADD COLUMN last_processed_attempt_id INTEGER;
ALTER TABLE item_state ADD COLUMN stable_since_attempt_id INTEGER;

-- Окно пауз: PauseLedger.Restore принимает сами замеры, а не медиану.
ALTER TABLE pause_stats ADD COLUMN samples_json TEXT NOT NULL DEFAULT '[]';

-- Поля AttemptFacts и StatusAttempt, которым нет колонки в §3.5.
ALTER TABLE attempts ADD COLUMN previous_letter TEXT;
ALTER TABLE attempts ADD COLUMN next_letter TEXT;
ALTER TABLE attempts ADD COLUMN chosen_option TEXT;
ALTER TABLE attempts ADD COLUMN gave_up INTEGER NOT NULL DEFAULT 0;
ALTER TABLE attempts ADD COLUMN mode TEXT NOT NULL DEFAULT 'memory';
ALTER TABLE attempts ADD COLUMN stop_error TEXT NOT NULL DEFAULT 'none';
ALTER TABLE attempts ADD COLUMN cross_alphabet_substitution INTEGER NOT NULL DEFAULT 0;
ALTER TABLE attempts ADD COLUMN phrase_start INTEGER NOT NULL DEFAULT 0;
ALTER TABLE attempts ADD COLUMN pair TEXT;
ALTER TABLE attempts ADD COLUMN all_graphemes_correct INTEGER NOT NULL DEFAULT 0;
ALTER TABLE attempts ADD COLUMN extra_lifts INTEGER NOT NULL DEFAULT 0;
ALTER TABLE attempts ADD COLUMN head_review_interval_days INTEGER;
