ALTER TABLE `students`
  ADD COLUMN `android_password_hash` varchar(255) NULL AFTER `nis`;

CREATE TABLE `student_tokens` (
  `id` int(11) NOT NULL AUTO_INCREMENT,
  `student_id` int(11) NOT NULL,
  `token_hash` char(64) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `created_at` datetime NOT NULL DEFAULT current_timestamp(),
  `expires_at` datetime NOT NULL,
  PRIMARY KEY (`id`),
  UNIQUE KEY `student_tokens_token_hash_uq` (`token_hash`),
  KEY `student_tokens_student_expires_idx` (`student_id`, `expires_at`),
  CONSTRAINT `student_tokens_student_fk` FOREIGN KEY (`student_id`) REFERENCES `students` (`id`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_general_ci;
