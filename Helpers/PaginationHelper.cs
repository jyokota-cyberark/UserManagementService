namespace UserManagementService.Helpers;

public static class PaginationHelper
{
    public static readonly int[] AllowedPageSizes = { 10, 15, 25, 50, 100 };

    public static int ValidatePageSize(int pageSize)
    {
        if (pageSize == 0) return AllowedPageSizes[0]; // Default page size

        if (!AllowedPageSizes.Contains(pageSize))
        {
            throw new ArgumentException($"Invalid pageSize. Allowed values are: {string.Join(", ", AllowedPageSizes)}.");
        }
        return pageSize;
    }

    public static int CalculateSkip(int page, int validatedPageSize)
    {
        if (page < 1) page = 1;
        return (page - 1) * validatedPageSize;
    }

    public static int CalculateTotalPages(int totalCount, int validatedPageSize)
    {
        return (int)Math.Ceiling((double)totalCount / validatedPageSize);
    }
}