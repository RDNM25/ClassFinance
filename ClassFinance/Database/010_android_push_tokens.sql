CREATE TABLE IF NOT EXISTS `student_push_tokens` (
  `id` int(11) NOT NULL AUTO_INCREMENT,
  `student_id` int(11) NOT NULL,
  `token_hash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `installation_id` text CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `session_expires_at` datetime NOT NULL,
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  `updated_at` datetime NOT NULL DEFAULT current_timestamp() ON UPDATE current_timestamp(),
  PRIMARY KEY (`id`),
  UNIQUE KEY `student_push_tokens_hash_uq` (`token_hash`),
  KEY `student_push_tokens_student_idx` (`student_id`),
  CONSTRAINT `student_push_tokens_student_fk`
    FOREIGN KEY (`student_id`) REFERENCES `students` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;
