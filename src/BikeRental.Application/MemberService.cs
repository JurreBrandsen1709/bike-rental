using BikeRental.Application.Infrastructure;
using BikeRental.Domain;
using Microsoft.EntityFrameworkCore;

namespace BikeRental.Application;

public class MemberService(BikeRentalDbContext db)
{
    public async Task<ServiceResult<Member>> CreateAsync(string name, string email)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return ServiceResult<Member>.Invalid("Name is required.");
        }

        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return ServiceResult<Member>.Invalid("A valid email address is required.");
        }

        var member = new Member { Name = name.Trim(), Email = email.Trim() };
        db.Members.Add(member);
        await db.SaveChangesAsync();
        return ServiceResult<Member>.Ok(member);
    }

    public Task<List<Member>> ListAsync() =>
        db.Members.AsNoTracking().OrderBy(m => m.Id).ToListAsync();
}
