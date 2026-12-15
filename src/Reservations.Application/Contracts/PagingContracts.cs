using System.ComponentModel.DataAnnotations;

namespace Reservations.Application.Contracts;

/// <summary>Page selection for list endpoints that can return many rows.</summary>
public class PageQuery
{
    public const int MaxPageSize = 100;

    /// <summary>Largest page number; keeps the row offset within <see cref="int"/>.</summary>
    public const int MaxPage = int.MaxValue / MaxPageSize;

    /// <summary>1-based page number.</summary>
    [Range(1, MaxPage)]
    public int Page { get; init; } = 1;

    /// <summary>Rows per page, 1–100.</summary>
    [Range(1, MaxPageSize)]
    public int PageSize { get; init; } = 20;

    public int Skip => (Page - 1) * PageSize;
}

/// <summary>One page of results.</summary>
/// <param name="Items">The rows on this page.</param>
/// <param name="Page">1-based page number.</param>
/// <param name="PageSize">Requested rows per page.</param>
/// <param name="TotalCount">Number of rows matching the filter across all pages.</param>
public sealed record PagedResponse<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
