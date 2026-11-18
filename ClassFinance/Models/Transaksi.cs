using System;

namespace ClassFinance.Models
{
    public class Transaksi
    {
        public int Id { get; set; }
        public int KelasId { get; set; }
        public JenisTransaksi Type { get; set; }
        public MetodeTransaksi Metode { get; set; } = MetodeTransaksi.Tunai;
        public decimal Amount { get; set; }
        public DateTime Date { get; set; }
        public string Description { get; set; }
        public int? TagihanSiswaId { get; set; }

        public int? SiswaId { get; set; }
        public string ProofFile { get; set; }
        public int? PaymentProofRequestId { get; set; }
        public string PaymentProofFileName { get; set; }
        public bool PaymentProofAvailable { get; set; }
        public string CreatedBy { get; set; }

        public bool AffectsKas { get; set; } = true;

        public bool IsRefund { get; set; }

        public bool IsPendingRefund { get; set; }
    }
}
