using UserManagementService.Models;

namespace UserManagementService.ViewModels;

public class UserListViewModel
{
    public IEnumerable<User> Users { get; set; } = new List<User>();
    public int CurrentPage { get; set; }
    public int TotalPages { get; set; }
    public int PageSize { get; set; }
    public int TotalCount { get; set; }
    public string? SearchTerm { get; set; }
    public string? DepartmentFilter { get; set; }
    public bool? IsActiveFilter { get; set; }
    public string? SortBy { get; set; }
    public IEnumerable<string> Departments { get; set; } = new List<string>();
}
