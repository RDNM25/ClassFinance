SET @kasmate_account_count := (SELECT COUNT(*) FROM `users`);

UPDATE `users`
SET `role` = 'admin'
WHERE @kasmate_account_count = 1;

SET @kasmate_account_count := NULL;
