using MyShell.LeaveDomain;
using Xunit;

namespace Leave.Domain.Tests;

/// <summary>Shared builders: a fixed today, the installing administrator, and an HR person known through the Organisation replica.</summary>
internal static class Support
{
    public static readonly DateOnly Today = new(2027, 3, 15);
    public static readonly LoginSubject Admin = Subject("admin");

    public static LoginSubject Subject(string value) => LoginSubject.Parse(value)!.Value;

    public static LeaveBook Accept(Result<LeaveBook> result) => Assert.IsType<Result<LeaveBook>.Accepted>(result).Value;

    public static Rejection Reject<T>(Result<T> result) => Assert.IsType<Result<T>.Rejected>(result).Reason;

    public static Access AdminOf(LeaveBook book) => book.AccessFor(Admin, Admin, Today);

    public static Access As(LeaveBook book, string subject, DateOnly? on = null) => book.AccessFor(Subject(subject), Admin, on ?? Today);

    /// <summary>A book where the "hr" login is Harriet, who holds the HR designation from a year ago.</summary>
    public static LeaveBook WithHr(out PersonId hr)
    {
        hr = PersonId.New();
        return LeaveBook.Empty.KnowLogin(Subject("hr"), hr).KnowDesignation(hr, Designation.Hr, Today.AddYears(-1), true);
    }
}
