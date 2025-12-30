using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using UserManagementService.Data;

namespace UserManagementService.Pages
{
    [Authorize(Roles = "Administrators")]
    public class PerformanceTestingModel : PageModel
    {
        private readonly ApplicationDbContext _context;

        public PerformanceTestingModel(ApplicationDbContext context)
        {
            _context = context;
        }

        public async Task OnGetAsync()
        {
            // Load initial dashboard data if needed
            await Task.CompletedTask;
        }
    }
}
