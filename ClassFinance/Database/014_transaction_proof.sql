ALTER TABLE `transaksi`
  ADD COLUMN `proof_file` varchar(255) NULL AFTER `note`,
  ADD COLUMN `proof_original_name` varchar(255) NULL AFTER `proof_file`;
