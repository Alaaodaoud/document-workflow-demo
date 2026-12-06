using DocFlow.Domain;

namespace DocFlow.UnitTests;

public class ApprovalStampTests
{
    private static readonly Guid Id = Guid.Parse("11111111-2222-3333-4444-555555555555");
    private static readonly DateTimeOffset At = new(2026, 3, 2, 11, 0, 0, TimeSpan.Zero);
    private const string Hash = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

    [Fact]
    public void Same_facts_always_give_the_same_stamp()
    {
        var first = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At);
        var second = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At);

        Assert.Equal(first, second);
        Assert.Equal(64, first.Length);
    }

    [Fact]
    public void The_time_zone_of_the_timestamp_does_not_matter()
    {
        var utc = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At);
        var plusThreeHours = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At.ToOffset(TimeSpan.FromHours(3)));

        Assert.Equal(utc, plusThreeHours);
    }

    [Fact]
    public void The_name_is_compared_without_case_or_surrounding_spaces()
    {
        var a = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At);
        var b = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "  PRIYA nair ", At);

        Assert.Equal(a, b);
    }

    [Fact]
    public void Changing_any_fact_changes_the_stamp()
    {
        var original = ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At);

        Assert.NotEqual(original, ApprovalStamp.Compute(Guid.NewGuid(), Hash, DocumentStatus.Approved, "Priya Nair", At));
        Assert.NotEqual(original, ApprovalStamp.Compute(Id, new string('c', 64), DocumentStatus.Approved, "Priya Nair", At));
        Assert.NotEqual(original, ApprovalStamp.Compute(Id, Hash, DocumentStatus.Rejected, "Priya Nair", At));
        Assert.NotEqual(original, ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Someone Else", At));
        Assert.NotEqual(original, ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At.AddTicks(1)));
    }

    [Fact]
    public void Display_code_is_four_groups_of_four()
    {
        var code = ApprovalStamp.ToDisplayCode(ApprovalStamp.Compute(Id, Hash, DocumentStatus.Approved, "Priya Nair", At));

        Assert.Matches("^[0-9A-F]{4}(-[0-9A-F]{4}){3}$", code);
    }
}
