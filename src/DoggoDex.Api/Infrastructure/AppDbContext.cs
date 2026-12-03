using DoggoDex.Api.Auth;
using DoggoDex.Api.Models;
using DoggoDex.Api.Photos;
using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Infrastructure;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<Owner> Owners => Set<Owner>();
    public DbSet<Establishment> Establishments => Set<Establishment>();
    public DbSet<Dog> Dogs => Set<Dog>();
    public DbSet<Review> Reviews => Set<Review>();

    /// <summary>Uploaded profile photos (DOG-15). Bytes live in the row; see <see cref="Photos.DatabasePhotoStorage"/>.</summary>
    public DbSet<ProfilePhoto> Photos => Set<ProfilePhoto>();

    /// <summary>Failed sign-ins per e-mail address (DOG-9), including addresses with no account.</summary>
    public DbSet<LoginAttempt> LoginAttempts => Set<LoginAttempt>();

    /// <summary>Issued refresh tokens (DOG-9): hash only, never the raw value. See <see cref="Auth.RefreshTokenService"/>.</summary>
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // --- USER ---
        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(u => u.Id);
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.Email).IsRequired();
            entity.Property(u => u.PasswordHash).IsRequired();
            entity.Property(u => u.Role)
                  .HasConversion<string>()
                  .IsRequired();
            entity.Property(u => u.CreatedAt).IsRequired();
        });

        // --- OWNER ---
        modelBuilder.Entity<Owner>(entity =>
        {
            entity.HasKey(o => o.Id);
            entity.HasIndex(o => o.UserId).IsUnique();
            entity.HasIndex(o => o.ShareableID).IsUnique();
            entity.Property(o => o.Slug).IsRequired().HasMaxLength(80);
            entity.HasIndex(o => o.Slug).IsUnique();
            entity.Property(o => o.Name).IsRequired();
            entity.Property(o => o.AggregateRating).HasColumnType("decimal(3,2)");

            entity.HasOne(o => o.User)
                  .WithOne(u => u.OwnerProfile)
                  .HasForeignKey<Owner>(o => o.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // --- ESTABLISHMENT ---
        modelBuilder.Entity<Establishment>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.UserId).IsUnique();
            entity.Property(e => e.Name).IsRequired();

            entity.HasOne(e => e.User)
                  .WithOne(u => u.EstablishmentProfile)
                  .HasForeignKey<Establishment>(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // --- DOG ---
        modelBuilder.Entity<Dog>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.HasIndex(d => d.ShareableID).IsUnique();
            entity.Property(d => d.Slug).IsRequired().HasMaxLength(80);
            entity.HasIndex(d => d.Slug).IsUnique();
            entity.Property(d => d.Name).IsRequired();
            entity.Property(d => d.AggregateRating).HasColumnType("decimal(3,2)");
            entity.Property(d => d.ReviewCount).IsRequired();

            entity.HasOne(d => d.Owner)
                  .WithMany(o => o.Dogs)
                  .HasForeignKey(d => d.OwnerId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // --- REVIEW ---
        modelBuilder.Entity<Review>(entity =>
        {
            entity.HasKey(r => r.Id);

            entity.Property(r => r.ReviewerType)
                  .HasConversion<string>()
                  .IsRequired();

            entity.Property(r => r.ModerationStatus)
                  .HasConversion<string>()
                  .IsRequired();

            entity.Property(r => r.CreatedAt).IsRequired();

            // Check constraints for rating bounds and target XOR condition
            entity.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Review_LeashManners", "\"LeashManners\" BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_Review_NoiseControl", "\"NoiseControl\" BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_Review_SocialReactivity", "\"SocialReactivity\" BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_Review_OwnerAttentiveness", "\"OwnerAttentiveness\" BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_Review_Cleanliness", "\"Cleanliness\" BETWEEN 1 AND 5");
                t.HasCheckConstraint("CK_Review_SingleTarget", "(\"OwnerId\" IS NOT NULL AND \"DogId\" IS NULL) OR (\"OwnerId\" IS NULL AND \"DogId\" IS NOT NULL)");
            });

            // Unique composite indexes to enforce one review per reviewer per target
            entity.HasIndex(r => new { r.ReviewerId, r.OwnerId })
                  .IsUnique()
                  .HasFilter("\"OwnerId\" IS NOT NULL");

            entity.HasIndex(r => new { r.ReviewerId, r.DogId })
                  .IsUnique()
                  .HasFilter("\"DogId\" IS NOT NULL");

            // Relationships
            entity.HasOne(r => r.Reviewer)
                  .WithMany(u => u.AuthoredReviews)
                  .HasForeignKey(r => r.ReviewerId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(r => r.Owner)
                  .WithMany(o => o.Reviews)
                  .HasForeignKey(r => r.OwnerId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(r => r.Dog)
                  .WithMany(d => d.Reviews)
                  .HasForeignKey(r => r.DogId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // --- PROFILE PHOTO (DOG-15) ---
        // A new table only: nothing here alters or drops an existing one. The bytes are a bytea column, which is
        // what makes a photo survive a deploy on Render's ephemeral filesystem.
        modelBuilder.Entity<ProfilePhoto>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.ContentType).IsRequired().HasMaxLength(64);
            entity.Property(p => p.Data).IsRequired();
            entity.Property(p => p.SizeBytes).IsRequired();
            entity.Property(p => p.UploadedByUserId).IsRequired();
            entity.Property(p => p.CreatedAt).IsRequired();

            // The per-user cap counts photos by owner on every upload; without this every upload is a scan.
            entity.HasIndex(p => p.UploadedByUserId);
        });

        // --- LOGIN ATTEMPT (DOG-9) ---
        // A new table only. Keyed by the normalised e-mail with no foreign key to Users on purpose: a lockout
        // row must be possible for an address that has no account, or the endpoint would leak which ones do.
        modelBuilder.Entity<LoginAttempt>(entity =>
        {
            entity.HasKey(a => a.Email);
            entity.Property(a => a.Email).HasMaxLength(256);
            entity.Property(a => a.Failures).IsRequired();
            entity.Property(a => a.UpdatedAt).IsRequired();

            // Stale rows are swept by UpdatedAt.
            entity.HasIndex(a => a.UpdatedAt);
        });

        // --- REFRESH TOKEN (DOG-9) ---
        // A new table only: nothing here alters or drops an existing one. The row holds a SHA-256 hash, never the
        // token itself, and the only foreign key is to Users with a cascade — no account, no sessions.
        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(t => t.Id);

            entity.Property(t => t.TokenHash).IsRequired().HasMaxLength(RefreshTokenService.HashBytes);
            entity.Property(t => t.CreatedAt).IsRequired();
            entity.Property(t => t.ExpiresAt).IsRequired();

            // Every validation looks the token up by hash; unique because two rows with one hash would be two
            // live sessions for one token, which is exactly what rotation exists to prevent.
            entity.HasIndex(t => t.TokenHash).IsUnique();

            // The sweep deletes by expiry, and revocation looks rows up by owner.
            entity.HasIndex(t => t.ExpiresAt);
            entity.HasIndex(t => t.UserId);

            entity.HasOne<User>()
                  .WithMany()
                  .HasForeignKey(t => t.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });
    }
}