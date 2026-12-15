using System.Reflection;
using FluentAssertions;
using MediatR;
using ShopHub.Application.Common;

namespace ShopHub.UnitTests.Application;

/// <summary>
/// L292: the validation pipeline checks page and page size of every IPagedRequest. A request that takes a page without
/// saying it is paged slips past that check, and page=-1 or page=2147483647 reaches the database as a negative OFFSET.
/// </summary>
public class PagedRequestTests
{
    [Fact]
    public void Every_request_with_a_page_and_a_page_size_is_a_paged_request()
    {
        var missing = typeof(PagingRules).Assembly.GetTypes()
            .Where(t => !t.IsAbstract && typeof(IBaseRequest).IsAssignableFrom(t))
            .Where(t => t.GetProperty("Page", BindingFlags.Public | BindingFlags.Instance)?.PropertyType == typeof(int)
                && t.GetProperty("PageSize", BindingFlags.Public | BindingFlags.Instance)?.PropertyType == typeof(int))
            .Where(t => !typeof(IPagedRequest).IsAssignableFrom(t))
            .Select(t => t.FullName)
            .ToList();

        missing.Should().BeEmpty("mọi yêu cầu có Page/PageSize phải khai IPagedRequest để được kiểm tra số trang");
    }

    private sealed record Paged(int Page, int PageSize) : IPagedRequest;

    [Theory]
    [InlineData(0, 20)]
    [InlineData(-1, 20)]
    [InlineData(int.MinValue, 20)]
    [InlineData(int.MaxValue, 100)]
    [InlineData(1, 0)]
    [InlineData(1, 101)]
    [InlineData(1, int.MaxValue)]
    public void Out_of_range_page_or_page_size_is_refused(int page, int size) =>
        PagingRules.Check(new Paged(page, size)).Should().NotBeEmpty();

    [Theory]
    [InlineData(1, 1)]
    [InlineData(PagingLimits.MaxPage, PagingLimits.MaxPageSize)]
    public void In_range_page_and_size_pass_and_their_offset_fits(int page, int size)
    {
        PagingRules.Check(new Paged(page, size)).Should().BeEmpty();
        ((long)(page - 1) * size).Should().BeLessThan(int.MaxValue);
    }
}
