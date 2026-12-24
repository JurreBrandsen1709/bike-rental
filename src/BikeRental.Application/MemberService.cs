using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BikeRental.Application;

/// <summary>Use cases for members.</summary>
public partial class MemberService(BikeRentalDbContext db, ILogger<MemberService> logger)
{
    /// <summary>Registers a member. The API has already validated the name and email address.</summary>
    public async Task<Member> CreateAsync(string name, string email)
    {
        var member = new Member { Name = name.Trim(), Email = email.Trim() };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        LogMemberCreated(logger, member.Id);
        return member;
    }

    public Task<List<Member>> ListAsync() =>
        db.Members.AsNoTracking().OrderBy(m => m.Id).ToListAsync();

    [LoggerMessage(Level = LogLevel.Information, Message = "Member {MemberId} created")]
    private static partial void LogMemberCreated(ILogger logger, int memberId);
}
