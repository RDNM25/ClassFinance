namespace ClassFinance.Models
{
    public sealed class Admin : Bendahara
    {
        public int? SelectedClassId { get; set; }

        public Admin()
        {
            Role = Role.Admin;
        }

        public override string GetDashboardTitle() => "Ringkasan kelas";
    }
}
