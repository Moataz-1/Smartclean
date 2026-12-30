using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Smartclean.Domain.Entities;
using Smartclean.Domain.Entities.CleanCheck;
using Smartclean.Domain.Entities.EmailAgent;
using Smartclean.Domain.Entities.Product;
using System.Reflection;

namespace Smartclean.infrastructure.Data
{
    public class AppDbContext : IdentityDbContext<AppUser>
    {
        public AppDbContext(DbContextOptions<AppDbContext> options)
            : base(options)
        {
        }

        public virtual DbSet<Category> Categories { get; set; }
        public virtual DbSet<Product> Products { get; set; }
        public virtual DbSet<Photo> Photos { get; set; }
        public virtual DbSet<Address> Addresses { get; set; }
        public DbSet<EmailJob> EmailJobs { get; set; }
        public DbSet<Company> Companies { get; set; }

        public DbSet<CompanyCustomer> CompanyCustomers { get; set; }
        public DbSet<CleaningLocation> CleaningLocations { get; set; }
        public DbSet<CustomerLocationAccess> CustomerLocationAccesses { get; set; }
        public DbSet<Contract> Contracts { get; set; }

        public DbSet<ContractLocation> ContractLocations { get; set; }

        public DbSet<ContractMonth> ContractMonths { get; set; }

        public DbSet<ContractLocationMonth> ContractLocationMonths { get; set; }

        public DbSet<EmployeeLocationAssignment> EmployeeLocationAssignments { get; set; }

        public DbSet<CleaningPlan> CleaningPlans { get; set; }
        public DbSet<CleaningPlanItem> CleaningPlanItems { get; set; }
        public DbSet<CleaningExecution> CleaningExecutions { get; set; }
        public DbSet<CleaningExecutionParticipant> CleaningExecutionParticipants { get; set; }
        public DbSet<CleaningExecutionCheck> CleaningExecutionChecks { get; set; }

        public DbSet<SiteEvaluation> SiteEvaluations { get; set; }

        public DbSet<CleaningComplaint> CleaningComplaints { get; set; }
        public DbSet<ComplaintEvent> ComplaintEvents { get; set; }
        public DbSet<OfficeInspection> OfficeInspections { get; set; }
        public DbSet<OfficeInspectionItem> OfficeInspectionItems { get; set; }
        public DbSet<OfficeInspectionPhoto> OfficeInspectionPhotos { get; set; }

        public DbSet<SiteMonthlyReport> SiteMonthlyReports { get; set; }
        public DbSet<ReportEmailPreference> ReportEmailPreferences { get; set; }
        public DbSet<ReportEmailDelivery> ReportEmailDeliveries { get; set; }
        public DbSet<MonthlyBonus> MonthlyBonuses { get; set; }
        public DbSet<MonthlyBonusShare> MonthlyBonusShares { get; set; }
        public DbSet<CleanCheckNotification> CleanCheckNotifications { get; set; }

        public DbSet<MailboxCheckpoint> MailboxCheckpoints { get; set; }
        public DbSet<AgentMessage> AgentMessages { get; set; }
        public DbSet<AgentAttachment> AgentAttachments { get; set; }
        public DbSet<AgentDailyQuota> AgentDailyQuotas { get; set; }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            modelBuilder.ApplyConfigurationsFromAssembly(
                Assembly.GetExecutingAssembly());
            modelBuilder.Entity<Product>()
                .HasOne(p => p.Category)
                .WithMany()
                .HasForeignKey(p => p.CategoryId)
                .OnDelete(DeleteBehavior.Restrict);

            modelBuilder.Entity<AppUser>()
                .HasIndex(user => user.NormalizedEmail)
                .IsUnique();

            modelBuilder.Entity<IdentityUserRole<string>>()
                .HasIndex(userRole => userRole.UserId)
                .IsUnique();
        }
    }
}