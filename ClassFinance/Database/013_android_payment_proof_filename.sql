ALTER TABLE `android_payment_requests`
  ADD COLUMN `proof_original_name` varchar(255) NULL AFTER `proof_file`;
