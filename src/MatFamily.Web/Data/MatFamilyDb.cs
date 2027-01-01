using MatFamily.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MatFamily.Data;

/// <summary>
/// MatFamily's own database (PostgreSQL), in the schema <c>matfamily</c> with its own migration history, on the connection the host gives
/// (<see cref="Hosting.IFamilyHost.ConnectionString"/>). No account, no session: a person is a row of <see cref="Person"/> with the host's id. Tables are PascalCase and
/// singular, the key is always <c>Id</c> (BIGINT), every record has CreateDate, CreateUserId, UpdateDate and UpdateUserId (filled in <see cref="Stamp"/>), and a record with
/// an <c>UpdateState</c> is deleted softly. After a save the open windows and apps of the circle are told (<see cref="LiveService"/>).
/// </summary>
public sealed class MatFamilyDb(DbContextOptions<MatFamilyDb> options, CurrentPerson? current = null, LiveService? live = null) : DbContext(options)
{
    /// <summary>The schema of every table of MatFamily, and of its migration history.</summary>
    public const string Schema = "matfamily";

    public const string HistoryTable = "__EFMigrationsHistory";

    public static DbContextOptionsBuilder Use(DbContextOptionsBuilder options, string connection)
        => options.UseNpgsql(connection, x => x.MigrationsHistoryTable(HistoryTable, Schema))
            // the contents of a deleted circle or list are meant to be gone with it
            .ConfigureWarnings(w => w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));

    public DbSet<Person> People => Set<Person>();

    public DbSet<Circle> Circles => Set<Circle>();

    public DbSet<Member> Members => Set<Member>();

    public DbSet<Invite> Invites => Set<Invite>();

    public DbSet<CalendarEvent> Events => Set<CalendarEvent>();

    public DbSet<EventMember> EventMembers => Set<EventMember>();

    public DbSet<EventChange> EventChanges => Set<EventChange>();

    public DbSet<FamilyList> Lists => Set<FamilyList>();

    public DbSet<ListItem> Items => Set<ListItem>();

    public DbSet<Recipe> Recipes => Set<Recipe>();

    public DbSet<Meal> Meals => Set<Meal>();

    public DbSet<Post> Posts => Set<Post>();

    public DbSet<PostComment> Comments => Set<PostComment>();

    public DbSet<PostLike> Likes => Set<PostLike>();

    public DbSet<Photo> Photos => Set<Photo>();

    public DbSet<PhotoContent> PhotoContents => Set<PhotoContent>();

    public DbSet<SentReminder> SentReminders => Set<SentReminder>();

    public DbSet<PushDevice> PushDevices => Set<PushDevice>();

    public DbSet<FamilySetting> Settings => Set<FamilySetting>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);

        b.Entity<Person>(e =>
        {
            e.ToTable("Person");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.Email).HasMaxLength(254);
            e.Property(x => x.TimeZone).HasMaxLength(64);
            e.Property(x => x.Language).HasMaxLength(5);
            e.HasOne<Circle>().WithMany().HasForeignKey(x => x.CurrentCircleId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Circle>(e =>
        {
            e.ToTable("Circle");
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Color).HasMaxLength(7);
            e.HasQueryFilter(x => x.UpdateState != SoftEntity.Deleted);
        });

        InCircle<Member>(b, "Member", e =>
        {
            e.HasIndex(x => x.PersonId);
            // one person is one member of a circle; who left may come back
            e.HasIndex(x => new { x.CircleId, x.PersonId }).IsUnique().HasFilter("\"PersonId\" IS NOT NULL AND \"UpdateState\" <> 0");
            e.HasIndex(x => x.FeedToken).IsUnique();
            e.HasOne<Person>().WithMany().HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Color).HasMaxLength(7);
        }, ownCircle: true);
        b.Entity<Member>().HasOne(x => x.Circle).WithMany(c => c.Members).HasForeignKey(x => x.CircleId).OnDelete(DeleteBehavior.Cascade);

        InCircle<Invite>(b, "Invite", e =>
        {
            e.HasIndex(x => x.Token).IsUnique();
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        }, ownCircle: true);
        b.Entity<Invite>().HasOne(x => x.Circle).WithMany().HasForeignKey(x => x.CircleId).OnDelete(DeleteBehavior.Cascade);

        InCircle<CalendarEvent>(b, "CalendarEvent", e =>
        {
            e.HasIndex(x => new { x.CircleId, x.StartDate });
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.Location).HasMaxLength(200);
            e.Property(x => x.Notes).HasMaxLength(5000);
            e.Property(x => x.Rule).HasMaxLength(200);
        });

        b.Entity<EventMember>(e =>
        {
            e.ToTable("EventMember");
            e.HasKey(x => new { x.EventId, x.MemberId });
            e.HasOne<CalendarEvent>().WithMany(x => x.Members).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<EventChange>(e =>
        {
            e.ToTable("EventChange");
            e.HasIndex(x => new { x.EventId, x.Date }).IsUnique();
            e.HasOne<CalendarEvent>().WithMany(x => x.Changes).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<CalendarEvent>().WithMany().HasForeignKey(x => x.MovedToId).OnDelete(DeleteBehavior.SetNull);
        });

        InCircle<FamilyList>(b, "FamilyList", e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Color).HasMaxLength(7);
        });

        InCircle<ListItem>(b, "ListItem", e =>
        {
            e.HasIndex(x => new { x.CircleId, x.DueDate });
            e.HasOne(x => x.List).WithMany(l => l.Items).HasForeignKey(x => x.ListId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.AssigneeId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.DoneById).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Text).HasMaxLength(300);
            e.Property(x => x.Quantity).HasMaxLength(40);
            e.Property(x => x.Notes).HasMaxLength(2000);
            e.Property(x => x.Rule).HasMaxLength(200);
        });

        InCircle<Recipe>(b, "Recipe", e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.Property(x => x.Ingredients).HasMaxLength(10000);
            e.Property(x => x.Steps).HasMaxLength(20000);
            e.Property(x => x.SourceUrl).HasMaxLength(1000);
            e.HasOne<Photo>().WithMany().HasForeignKey(x => x.PhotoId).OnDelete(DeleteBehavior.SetNull);
        });

        InCircle<Meal>(b, "Meal", e =>
        {
            e.HasIndex(x => new { x.CircleId, x.Date });
            e.HasOne(x => x.Recipe).WithMany().HasForeignKey(x => x.RecipeId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Text).HasMaxLength(200);
        });

        InCircle<Post>(b, "Post", e =>
        {
            e.HasIndex(x => new { x.CircleId, x.CreateDate });
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Text).HasMaxLength(Post.MaxLength);
        });

        InCircle<PostComment>(b, "PostComment", e =>
        {
            e.HasOne<Post>().WithMany(p => p.Comments).HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.AuthorId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Text).HasMaxLength(2000);
        });

        b.Entity<PostLike>(e =>
        {
            e.ToTable("PostLike");
            e.HasKey(x => new { x.PostId, x.MemberId });
            e.HasOne<Post>().WithMany(p => p.Likes).HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Member>().WithMany().HasForeignKey(x => x.MemberId).OnDelete(DeleteBehavior.Cascade);
        });

        InCircle<Photo>(b, "Photo", e =>
        {
            e.HasOne<Post>().WithMany(p => p.Photos).HasForeignKey(x => x.PostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Content).WithOne().HasForeignKey<PhotoContent>(x => x.Id).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.ContentType).HasMaxLength(40);
        });

        b.Entity<PhotoContent>(e =>
        {
            e.ToTable("PhotoContent");
            e.Property(x => x.Id).ValueGeneratedNever();
        });

        b.Entity<SentReminder>(e =>
        {
            e.ToTable("SentReminder");
            e.HasKey(x => new { x.EventId, x.PersonId, x.Date });
            e.HasOne<CalendarEvent>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Person>().WithMany().HasForeignKey(x => x.PersonId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<PushDevice>(e =>
        {
            e.ToTable("PushDevice");
            e.HasIndex(x => x.Endpoint).IsUnique();
            e.HasIndex(x => x.UserId);
            e.HasOne<Person>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Endpoint).HasMaxLength(1000);
            e.Property(x => x.P256dh).HasMaxLength(200);
            e.Property(x => x.Auth).HasMaxLength(100);
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Language).HasMaxLength(5);
        });

        b.Entity<FamilySetting>(e =>
        {
            e.ToTable("Setting");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.VapidPublicKey).HasMaxLength(100);
            e.Property(x => x.VapidPrivateKey).HasMaxLength(100);
        });
    }

    /// <summary>What every table of a circle has: the index and the key to the circle (gone with it), and the filter that hides deleted records.</summary>
    private static void InCircle<T>(ModelBuilder b, string table, Action<EntityTypeBuilder<T>> more, bool ownCircle = false)
        where T : CircleEntity
        => b.Entity<T>(e =>
        {
            e.ToTable(table);
            e.HasIndex(x => x.CircleId);
            if (!ownCircle)
            {
                e.HasOne<Circle>().WithMany().HasForeignKey(x => x.CircleId).OnDelete(DeleteBehavior.Cascade);
            }

            e.HasQueryFilter(x => x.UpdateState != SoftEntity.Deleted);
            more(e);
        });

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var circles = Stamp();
        var count = base.SaveChanges(acceptAllChangesOnSuccess);
        Tell(circles);
        return count;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var circles = Stamp();
        var count = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        Tell(circles);
        return count;
    }

    private void Tell(HashSet<long> circles)
    {
        circles.Remove(0);
        if (live is { Count: > 0 } && circles.Count > 0)
        {
            _ = live.ChangedAsync(circles, current?.Tab);
        }
    }

    /// <summary>Fills the audit columns and turns the delete of a soft record into UpdateState 0. Answers the circles something changed in.</summary>
    private HashSet<long> Stamp()
    {
        var now = DateTime.UtcNow;
        var user = current?.Id;
        var circles = new HashSet<long>();
        foreach (var entry in ChangeTracker.Entries<Entity>().ToList())
        {
            var entity = entry.Entity;
            if (entry.State == EntityState.Deleted && entity is SoftEntity soft)
            {
                entry.State = EntityState.Modified;
                soft.UpdateState = SoftEntity.Deleted;
            }

            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                // whatever way a text came: PostgreSQL refuses a NUL in it
                foreach (var text in entry.Properties.Where(p => p.Metadata.ClrType == typeof(string) && p.CurrentValue is string value && value.Contains('\0')))
                {
                    text.CurrentValue = Fields.Clean((string)text.CurrentValue!);
                }
            }

            switch (entry.State)
            {
                case EntityState.Added:
                    if (entity.CreateDate == default)
                    {
                        entity.CreateDate = now;
                    }

                    entity.CreateUserId ??= user;
                    entity.UpdateDate = now;
                    entity.UpdateUserId = user ?? entity.CreateUserId;
                    break;
                case EntityState.Modified:
                    entity.UpdateDate = now;
                    entity.UpdateUserId = user ?? entity.UpdateUserId;
                    if (entity is SoftEntity { UpdateState: not SoftEntity.Deleted } updated)
                    {
                        updated.UpdateState = SoftEntity.Updated;
                    }

                    break;
                default:
                    continue;
            }

            switch (entity)
            {
                case CircleEntity x:
                    circles.Add(x.CircleId);
                    break;
                case Circle x:
                    circles.Add(x.Id);
                    break;
            }
        }

        return circles;
    }
}

/// <summary>For <c>dotnet ef migrations add</c>: no database is needed to create a migration.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<MatFamilyDb>
{
    public MatFamilyDb CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<MatFamilyDb>();
        MatFamilyDb.Use(options, "Host=localhost;Database=matfamily;Username=matfamily;Password=matfamily");
        return new MatFamilyDb(options.Options);
    }
}
