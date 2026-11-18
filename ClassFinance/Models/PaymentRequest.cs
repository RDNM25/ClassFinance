using System;
using System.Globalization;
using System.Windows.Media.Imaging;

namespace ClassFinance.Models
{
    public sealed class PaymentRequest
    {
        public int Id { get; set; }
        public int BillStudentId { get; set; }
        public int StudentId { get; set; }
        public string StudentName { get; set; } = string.Empty;
        public string StudentNis { get; set; } = string.Empty;
        public string StudentNisLabel => string.IsNullOrWhiteSpace(StudentNis) ? "NIS belum tersedia" : $"NIS {StudentNis}";
        public string ClassName { get; set; } = string.Empty;
        public string BillName { get; set; } = string.Empty;
        public decimal Amount { get; set; }
        public string Method { get; set; } = string.Empty;
        public string MethodLabel => Method?.ToUpperInvariant() switch
        {
            "QRIS" => "QRIS",
            "TF" => "Transfer / e-wallet",
            _ => "Tunai"
        };
        public string MethodCaption => $"Metode: {MethodLabel}";
        public bool ProofAvailable { get; set; }
        public string ProofFileName { get; set; } = string.Empty;
        public BitmapImage ProofThumbnail { get; set; }
        public string ProofFileType => System.IO.Path.GetExtension(ProofFileName).ToUpperInvariant() switch
        {
            ".PDF" => "PDF",
            ".PNG" => "PNG",
            ".JPG" or ".JPEG" => "IMG",
            ".WEBP" => "WEBP",
            _ => "FILE"
        };
        public DateTime CreatedAt { get; set; }
        public string CreatedAtLabel => CreatedAt.ToString("dd MMM yyyy · HH:mm", CultureInfo.GetCultureInfo("id-ID"));
    }
}
