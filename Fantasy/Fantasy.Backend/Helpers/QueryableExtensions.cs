using Fantasy.Shared.DTOs;

namespace Fantasy.Backend.Helpers;

public static class QueryableExtensions
{
    // Suficiente para los 104 partidos de un Mundial, sin permitir volcar tablas enteras.
    private const int MaxRecordsNumber = 200;

    public static IQueryable<T> Paginate<T>(this IQueryable<T> queryable, PaginationDTO pagination)
    {
        var recordsNumber = Math.Clamp(pagination.RecordsNumber, 1, MaxRecordsNumber);
        var page = Math.Max(pagination.Page, 1);

        return queryable
            .Skip((page - 1) * recordsNumber)
            .Take(recordsNumber);
    }
}
