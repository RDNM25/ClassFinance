using System.Linq;
using System.Globalization;
using System.Threading.Tasks;
using ClassFinance.Services;

namespace ClassFinance.Models
{
    public sealed class HasilPengingatTagihan
    {
        public int JumlahTerkirim { get; set; }
        public int JumlahSiswaBelumLunas { get; set; }
        public decimal TotalSisa { get; set; }
    }

    public class Notifikasi
    {
        private const string JudulPengingatMingguan = "Pengingat Pembayaran";
        private const string JudulPengingatAkhirMinggu = "Pengingat Akhir Minggu";
        private static readonly CultureInfo IdId = CultureInfo.GetCultureInfo("id-ID");

        public int Id { get; set; }
        public int UserId { get; set; }
        public int? BillId { get; set; }
        public string Title { get; set; }
        public string Message { get; set; }
        public bool IsRead { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.Now;

        public void MarkAsRead() => IsRead = true;

        public static async Task<Notifikasi> KirimAsync(int userId, string title, string message, int? billId = null)
        {
            var n = Buat(userId, title, message, billId);
            DataStore.Instance.NotifikasiList.Add(n);
            await DataStore.Instance.SaveChangesAsync();
            return n;
        }

        public static async Task KirimUntukTagihanBaruAsync(int kelasId, int tagihanId)
        {
            if (TambahkanUntukTagihanBaru(kelasId, tagihanId) > 0)
                await DataStore.Instance.SaveChangesAsync();
        }

        internal static int TambahkanUntukTagihanBaru(int kelasId, int tagihanId)
        {
            var tagihan = DataStore.Instance.TagihanList.First(t => t.Id == tagihanId);
            if (tagihan.IsArchived || !tagihan.IsWeeklyOccurrence && !tagihan.IsIuranKhusus)
                throw new InvalidOperationException("Tagihan ini tidak dapat dikirimkan kepada siswa.");

            var store = DataStore.Instance;
            var entries = store.TagihanSiswaList.Where(x => x.TagihanId == tagihanId).ToDictionary(x => x.SiswaId);
            var created = 0;
            var title = tagihan.IsWeeklyOccurrence ? "Tagihan Baru" : "Iuran Baru";
            foreach (var siswa in store.Users.OfType<Siswa>().Where(s => s.KelasId == kelasId))
            {
                var period = tagihan.IsWeeklyOccurrence ? PeriodLabel(tagihan) : tagihan.Name;
                var remaining = entries.TryGetValue(siswa.Id, out var entry) ? entry.AmountDue : tagihan.Amount;
                var category = tagihan.IsWeeklyOccurrence ? "Tagihan" : "Iuran";
                store.NotifikasiList.Add(Buat(siswa.Id, title,
                    $"{category} '{period}' sebesar Rp{tagihan.Amount.ToString("N0", IdId)} telah dibuat. Sisa pembayaran Anda Rp{remaining.ToString("N0", IdId)}.", tagihan.Id));
                created++;
            }

            return created;
        }

        public static async Task KirimPembaruanJadwalMingguanAsync(JadwalTagihanMingguan schedule)
        {
            var store = DataStore.Instance;
            var effectiveWeek = schedule.StartsOn.ToString("dd MMM yyyy", IdId);
            var message = schedule.IsActive
                ? $"Jadwal iuran mingguan diperbarui. Mulai minggu {effectiveWeek}, nominalnya Rp{schedule.Amount.ToString("N0", IdId)} per siswa. Tagihan untuk minggu yang sudah terbit tetap mengikuti nominal sebelumnya."
                : $"Jadwal iuran mingguan '{schedule.Name}' dijeda. Tagihan untuk minggu yang sudah terbit tetap harus dibayar sesuai nominalnya.";
            var created = 0;

            foreach (var student in store.Users.OfType<Siswa>().Where(x => x.KelasId == schedule.KelasId))
            {
                store.NotifikasiList.Add(Buat(student.Id, "Jadwal Tagihan Diperbarui", message, null));
                created++;
            }

            if (created > 0)
                await store.SaveChangesAsync();
        }

        public static decimal HitungTotalSisaTagihanSiswa(int siswaId, int kelasId)
        {
            var store = DataStore.Instance;
            var classBillIds = store.TagihanList
                .Where(bill => bill.KelasId == kelasId)
                .Select(bill => bill.Id)
                .ToHashSet();

            return store.TagihanSiswaList
                .Where(entry => entry.SiswaId == siswaId && classBillIds.Contains(entry.TagihanId) &&
                                entry.AmountDue > 0 && entry.Status != StatusTagihan.Proses &&
                                entry.Status != StatusTagihan.Lunas)
                .Sum(entry => entry.AmountDue);
        }

        public static async Task<HasilPengingatTagihan> KirimPengingatTagihanAsync(int tagihanId)
        {
            var store = DataStore.Instance;
            var bill = store.TagihanList.FirstOrDefault(x => x.Id == tagihanId)
                ?? throw new InvalidOperationException("Tagihan tidak ditemukan.");
            if (bill.IsArchived || !bill.IsWeeklyOccurrence && !bill.IsIuranKhusus)
                throw new InvalidOperationException("Pengingat tidak tersedia untuk tagihan ini.");

            var dueEntries = store.TagihanSiswaList
                .Where(x => x.TagihanId == tagihanId && x.AmountDue > 0 && x.Status != StatusTagihan.Proses && x.Status != StatusTagihan.Lunas)
                .ToList();
            var totalSisaByStudent = dueEntries.ToDictionary(
                entry => entry.SiswaId,
                entry => HitungTotalSisaTagihanSiswa(entry.SiswaId, bill.KelasId));
            var result = new HasilPengingatTagihan
            {
                JumlahSiswaBelumLunas = dueEntries.Count,
                TotalSisa = totalSisaByStudent.Values.Sum()
            };
            var reminderTitle = bill.IsIuranKhusus ? "Pengingat Iuran" : JudulPengingatMingguan;

            foreach (var entry in dueEntries)
            {
                var totalSisa = totalSisaByStudent[entry.SiswaId];
                var message = $"Anda belum membayar uang kas sebesar Rp {totalSisa.ToString("N0", IdId)}. Silakan membayar langsung kepada Bendahara.";
                store.NotifikasiList.Add(Buat(entry.SiswaId, reminderTitle, message, tagihanId));
                result.JumlahTerkirim++;
            }

            if (result.JumlahTerkirim > 0)
                await store.SaveChangesAsync();

            return result;
        }

        public static async Task<int> KirimPengingatAkhirMingguAsync(DateTime periodEnd)
        {
            var store = DataStore.Instance;
            var bills = store.TagihanList
                .Where(bill => bill.IsWeeklyOccurrence && bill.PeriodEnd?.Date == periodEnd.Date)
                .ToList();
            var dueEntryCount = 0;
            var createdCount = 0;

            foreach (var bill in bills)
            {
                var dueEntries = store.TagihanSiswaList
                    .Where(entry => entry.TagihanId == bill.Id && entry.AmountDue > 0 &&
                                    entry.Status != StatusTagihan.Proses && entry.Status != StatusTagihan.Lunas)
                    .ToList();
                dueEntryCount += dueEntries.Count;

                foreach (var entry in dueEntries)
                {
                    var alreadySent = store.NotifikasiList.Any(notification =>
                        notification.UserId == entry.SiswaId && notification.BillId == bill.Id &&
                        notification.Title == JudulPengingatAkhirMinggu);
                    if (alreadySent)
                        continue;

                    var week = PeriodLabel(bill);
                    var message = $"Tagihan untuk {week} belum lunas. Sisa tagihan Rp{entry.AmountDue.ToString("N0", IdId)}. Silakan membayar langsung kepada Bendahara.";
                    store.NotifikasiList.Add(Buat(entry.SiswaId, JudulPengingatAkhirMinggu, message, bill.Id));
                    createdCount++;
                }
            }

            if (dueEntryCount > 0)
                await store.SaveChangesAsync();

            return createdCount;
        }

        private static Notifikasi Buat(int userId, string title, string message, int? billId) => new()
        {
            Id = DataStore.Instance.NextNotifikasiId(),
            UserId = userId,
            BillId = billId,
            Title = title,
            Message = message,
            IsRead = false,
            CreatedAt = DateTime.Now
        };

        private static string PeriodLabel(Tagihan bill)
        {
            if (!bill.PeriodStart.HasValue || !bill.PeriodEnd.HasValue)
                return bill.Name;
            var week = JadwalTagihanMingguanService.GetWeekNumber(bill);
            return $"Minggu ke-{week}, {bill.PeriodStart.Value.ToString("dd MMM", IdId)}–{bill.PeriodEnd.Value.ToString("dd MMM yyyy", IdId)}";
        }
    }
}
