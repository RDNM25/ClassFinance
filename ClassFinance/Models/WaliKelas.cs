using System.Collections.Generic;
using System.Linq;
using ClassFinance.Services;

namespace ClassFinance.Models
{
    public class WaliKelas : User
    {
        public int KelasId { get; set; }

        public WaliKelas()
        {
            Role = Role.WaliKelas;
        }

        public override string GetDashboardTitle() => "Dashboard Wali Kelas";
    }
}
