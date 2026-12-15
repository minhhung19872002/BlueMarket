using FluentAssertions;
using ShopHub.Application.Common;

namespace ShopHub.UnitTests.Application;

/// <summary>L293: a date left out of a request body arrives as year 1 and is refused before a handler computes with it.</summary>
public class CalendarRulesTests
{
    private sealed record Range(DateOnly From, DateOnly To, DateTimeOffset? At = null);

    [Fact]
    public void A_missing_date_is_refused_by_name()
    {
        var failures = CalendarRules.Check(new Range(default, new DateOnly(2027, 1, 31))).ToList();
        failures.Select(f => f.PropertyName).Should().Equal(nameof(Range.From));
    }

    [Fact]
    public void Year_9999_and_year_1_instants_are_refused_and_an_absent_optional_one_is_fine()
    {
        CalendarRules.Check(new Range(new DateOnly(2027, 1, 1), new DateOnly(9999, 12, 31))).Should().ContainSingle();
        CalendarRules.Check(new Range(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2), DateTimeOffset.MinValue)).Should().ContainSingle();
        CalendarRules.Check(new Range(new DateOnly(2027, 1, 1), new DateOnly(2027, 1, 2))).Should().BeEmpty();
    }
}
