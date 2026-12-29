using Microsoft.EntityFrameworkCore;
using Smartclean.Domain.Constants;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.infrastructure.Data;

namespace Smartclean.infrastructure.Repositories.CleanCheck;

internal static class NotificationFanout
{
    internal static async Task Customers(AppDbContext db,int c,int l,string key,string text,DateTime now,CancellationToken ct)
    {
        var ids = await db.CustomerLocationAccesses.Where(x => x.CompanyId == c && x.LocationId == l)
            .Select(x => x.CompanyCustomer.CustomerUserId).Distinct().ToListAsync(ct);
        db.CleanCheckNotifications.AddRange(ids.Select(id => New(id,AppRoles.Customer,c,l,key,text,now)));
    }
    internal static async Task Admins(AppDbContext db,int c,int l,string key,string text,DateTime now,CancellationToken ct)
    {
        var admins = await (from ur in db.UserRoles join r in db.Roles on ur.RoleId equals r.Id
                            join u in db.Users on ur.UserId equals u.Id
                            where (r.Name == AppRoles.Admin || r.Name == AppRoles.SuperAdmin) && u.IsApproved && u.EmailConfirmed
                            select new { u.Id,r.Name }).Distinct().ToListAsync(ct);
        db.CleanCheckNotifications.AddRange(admins.Select(a => New(a.Id,a.Name!,c,l,key,text,now)));
    }
    internal static CleanCheckNotification New(string id,string role,int c,int l,string key,string text,DateTime now) =>
        new() { RecipientUserId=id, RecipientRole=role,CompanyId=c,LocationId=l,EventKey=key,Message=text,CreatedAtUtc=now };
}
