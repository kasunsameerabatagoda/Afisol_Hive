using HiveP.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HiveP.Infrastructure.Persistence;

public sealed class HivePDbContext : DbContext
{
    public HivePDbContext(DbContextOptions<HivePDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<ChatMember> ChatMembers => Set<ChatMember>();
    public DbSet<Message> Messages => Set<Message>();
    public DbSet<MessageReaction> MessageReactions => Set<MessageReaction>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<DocumentAnalysis> DocumentAnalyses => Set<DocumentAnalysis>();
    public DbSet<ProjectTask> ProjectTasks => Set<ProjectTask>();
    public DbSet<AgentDefinition> Agents => Set<AgentDefinition>();
    public DbSet<AgentAccessKey> AccessKeys => Set<AgentAccessKey>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<PermissionScope> PermissionScopes => Set<PermissionScope>();
    public DbSet<ScopeAuditLog> ScopeAuditLogs => Set<ScopeAuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.ToTable("users");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Email).IsUnique();
        });

        modelBuilder.Entity<Chat>(e =>
        {
            e.ToTable("chats");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<ChatMember>(e =>
        {
            e.ToTable("chat_members");
            e.HasKey(x => new { x.ChatId, x.UserId });
        });

        modelBuilder.Entity<Message>(e =>
        {
            e.ToTable("chat_messages");
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ChatId, x.Sequence }).IsUnique();
            e.HasIndex(x => new { x.SenderId, x.CreatedAt });
        });

        modelBuilder.Entity<Attachment>(e =>
        {
            e.ToTable("attachments");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<DocumentAnalysis>(e =>
        {
            e.ToTable("bob_analyses");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<ProjectTask>(e =>
        {
            e.ToTable("project_tasks");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<AgentDefinition>(e =>
        {
            e.ToTable("agents");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<AgentAccessKey>(e =>
        {
            e.ToTable("agent_access_keys");
            e.HasKey(x => x.Id);
        });

        modelBuilder.Entity<Department>(e =>
        {
            e.ToTable("departments");
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<PermissionScope>(e =>
        {
            e.ToTable("permission_scopes");
            e.HasKey(x => x.Id);
            e.Property(x => x.TargetType).HasMaxLength(16).IsRequired();
            e.Property(x => x.PresetName).HasMaxLength(64).IsRequired();
            e.HasIndex(x => new { x.TargetType, x.TargetId }).IsUnique();
        });

        modelBuilder.Entity<ScopeAuditLog>(e =>
        {
            e.ToTable("scope_audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.TargetType).HasMaxLength(16).IsRequired();
            e.Property(x => x.RequiredDepartment).HasMaxLength(64);
            e.Property(x => x.Outcome).HasMaxLength(16).IsRequired();
            e.HasIndex(x => x.CreatedAt);
        });

        modelBuilder.Entity<MessageReaction>(e =>
        {
            e.ToTable("message_reactions");
            e.HasKey(x => x.Id);
            e.Property(x => x.Emoji).HasMaxLength(16).IsRequired();
            e.HasIndex(x => new { x.MessageId, x.UserId, x.Emoji }).IsUnique();
            e.HasOne<Message>()
                .WithMany(m => m.Reactions)
                .HasForeignKey(x => x.MessageId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
