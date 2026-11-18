SET @rename_installation_column = IF(
  EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema = DATABASE()
      AND table_name = 'student_push_tokens'
      AND column_name = 'fcm_token'
  ) AND NOT EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema = DATABASE()
      AND table_name = 'student_push_tokens'
      AND column_name = 'installation_id'
  ),
  'ALTER TABLE `student_push_tokens` CHANGE COLUMN `fcm_token` `installation_id` text CHARACTER SET ascii COLLATE ascii_bin NOT NULL',
  'SELECT 1'
);
PREPARE kasmate_migration FROM @rename_installation_column;
EXECUTE kasmate_migration;
DEALLOCATE PREPARE kasmate_migration;

SET @add_session_expiry = IF(
  NOT EXISTS (
    SELECT 1 FROM information_schema.columns
    WHERE table_schema = DATABASE()
      AND table_name = 'student_push_tokens'
      AND column_name = 'session_expires_at'
  ),
  'ALTER TABLE `student_push_tokens` ADD COLUMN `session_expires_at` datetime NOT NULL DEFAULT ''1970-01-01 00:00:00'' AFTER `installation_id`',
  'SELECT 1'
);
PREPARE kasmate_migration FROM @add_session_expiry;
EXECUTE kasmate_migration;
DEALLOCATE PREPARE kasmate_migration;
