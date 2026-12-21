-- V0001__initial: часть схемы ARCHITECTURE.md §3.5, нужная релизу 0.0.1 (один ученик, блок 1, без бумаги, согласий и чернил).
-- Таблица schema_migrations создаётся самим MigrationRunner и в скрипт не входит.
-- Времена — UTC ISO-8601, даты занятий — локальные YYYY-MM-DD.

CREATE TABLE profiles (
  id INTEGER PRIMARY KEY, display_name TEXT NOT NULL, avatar_key TEXT NOT NULL, birth_year INTEGER,
  ui_lang TEXT NOT NULL DEFAULT 'ru', teach_style TEXT NOT NULL, print_style TEXT NOT NULL, pack_id TEXT NOT NULL,
  handedness TEXT NOT NULL DEFAULT 'right', name_latin TEXT,
  school_english_json TEXT,
  matte_film_confirmed_at TEXT,
  course_started_on TEXT, created_at TEXT NOT NULL, archived_at TEXT);

CREATE TABLE sessions (id INTEGER PRIMARY KEY, profile_id INTEGER NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
  kind TEXT NOT NULL,
  local_date TEXT NOT NULL, nominal_week INTEGER, started_at TEXT NOT NULL, ended_at TEXT, end_reason TEXT,
  active_ms INTEGER, writing_ms INTEGER, planner_version TEXT NOT NULL, config_hash TEXT NOT NULL, seed INTEGER NOT NULL,
  plan_json TEXT NOT NULL, choices_json TEXT, checkpoint_json TEXT);

-- Отступление от §3.5: колонки task_id нет (таблица session_tasks появится вместе с планировщиком занятия).
CREATE TABLE attempts (id INTEGER PRIMARY KEY, profile_id INTEGER NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
  session_id INTEGER REFERENCES sessions(id) ON DELETE SET NULL,
  item_id TEXT NOT NULL, card_kind TEXT NOT NULL, exercise_code TEXT NOT NULL, support_level TEXT, letter_context TEXT,
  started_at TEXT NOT NULL, local_date TEXT NOT NULL, latency_ms INTEGER, duration_ms INTEGER,
  outcome TEXT NOT NULL,
  axis_selection TEXT, axis_execution TEXT, implicit INTEGER NOT NULL DEFAULT 0, measurement_only INTEGER NOT NULL DEFAULT 0,
  form REAL, process_ok INTEGER, decision TEXT, written_text TEXT, xscript_char TEXT, confidence TEXT,
  hint_used INTEGER NOT NULL DEFAULT 0, show_again_used INTEGER NOT NULL DEFAULT 0, restarts INTEGER NOT NULL DEFAULT 0,
  completion TEXT, feedback_json TEXT, evaluator_version TEXT, config_hash TEXT, experiment_json TEXT,
  summary_json BLOB);
CREATE INDEX ix_attempts_item ON attempts(profile_id, item_id, started_at DESC);
CREATE INDEX ix_attempts_date ON attempts(profile_id, local_date);

CREATE TABLE item_state (profile_id INTEGER NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
  item_id TEXT NOT NULL,
  status TEXT NOT NULL,
  support_level TEXT NOT NULL, memory_delay_step INTEGER NOT NULL DEFAULT 0, first_encounter_on TEXT,
  last_seen TEXT, status_changed_at TEXT, contexts_json TEXT, confusions_json TEXT,
  xscript_count INTEGER NOT NULL DEFAULT 0, xscript_opportunities INTEGER NOT NULL DEFAULT 0, vowel_errors INTEGER NOT NULL DEFAULT 0,
  repair_json TEXT,
  flags_json TEXT, PRIMARY KEY (profile_id, item_id));

CREATE TABLE card_state (profile_id INTEGER NOT NULL, item_id TEXT NOT NULL,
  card_kind TEXT NOT NULL,
  box INTEGER NOT NULL, due_on TEXT NOT NULL, trap_boost_active INTEGER NOT NULL, lapses INTEGER NOT NULL DEFAULT 0,
  last_outcome TEXT, last_advanced_on TEXT,
  word_pool TEXT,
  PRIMARY KEY (profile_id, item_id, card_kind),
  FOREIGN KEY (profile_id, item_id) REFERENCES item_state(profile_id, item_id) ON DELETE CASCADE);
CREATE INDEX ix_cards_due ON card_state(profile_id, due_on);

CREATE TABLE pause_stats (profile_id INTEGER NOT NULL REFERENCES profiles(id) ON DELETE CASCADE, exercise_kind TEXT NOT NULL,
  median_pause_ms REAL NOT NULL, samples INTEGER NOT NULL, updated_on TEXT NOT NULL, PRIMARY KEY (profile_id, exercise_kind));
