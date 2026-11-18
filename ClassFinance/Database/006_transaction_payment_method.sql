
ALTER TABLE `transaksi`
  ADD COLUMN `payment_method` varchar(16) NOT NULL DEFAULT 'TUNAI' AFTER `type`;
