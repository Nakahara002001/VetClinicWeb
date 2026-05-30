using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using VetClinicWeb.Models;

namespace VetClinicWeb.Data;

public partial class ApplicationDbContext : DbContext
{
    public ApplicationDbContext()
    {
    }

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Animal> Animals { get; set; }

    public virtual DbSet<Appointment> Appointments { get; set; }

    public virtual DbSet<Finance> Finances { get; set; }

    public virtual DbSet<Inventory> Inventories { get; set; }

    public virtual DbSet<InventoryMovement> InventoryMovements { get; set; }

    public virtual DbSet<MedicalCard> MedicalCards { get; set; }

    public virtual DbSet<MedicalRecord> MedicalRecords { get; set; }

    public virtual DbSet<Service> Services { get; set; }

    public virtual DbSet<User> Users { get; set; }

    public virtual DbSet<Vaccination> Vaccinations { get; set; }

    public virtual DbSet<VolunteerActivity> VolunteerActivities { get; set; }

    public virtual DbSet<VolunteerTask> VolunteerTasks { get; set; }

    public virtual DbSet<VwAppointmentsFull> VwAppointmentsFulls { get; set; }

    public virtual DbSet<VwClientHistory> VwClientHistories { get; set; }

    public virtual DbSet<VwFinanceReport> VwFinanceReports { get; set; }

    public virtual DbSet<VwInventoryStatus> VwInventoryStatuses { get; set; }

    public virtual DbSet<VwMedicalCardFull> VwMedicalCardFulls { get; set; }

    public virtual DbSet<VwPopularService> VwPopularServices { get; set; }

    public virtual DbSet<VwVetWorkload> VwVetWorkloads { get; set; }

    public virtual DbSet<VwVolunteerTask> VwVolunteerTasks { get; set; }

    // Новые таблицы для блокировки
    public virtual DbSet<LoginAttempt> LoginAttempts { get; set; }
    public virtual DbSet<AccountLock> AccountLocks { get; set; }

    // Препараты, списанные на приём
    public virtual DbSet<AppointmentMedicine> AppointmentMedicines { get; set; }

    // Уведомления волонтёров
    public virtual DbSet<VolunteerNotification> VolunteerNotifications { get; set; }

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseSqlServer("Server=localhost;Database=VetClinicDB;Trusted_Connection=True;TrustServerCertificate=True");
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // ============================================
        // НОВЫЕ ТАБЛИЦЫ ДЛЯ БЛОКИРОВКИ
        // ============================================
        // ============================================
        // ПРЕПАРАТЫ НА ПРИЁМ
        // ============================================
        modelBuilder.Entity<AppointmentMedicine>(entity =>
        {
            entity.ToTable("AppointmentMedicines");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Quantity).HasColumnType("decimal(10,2)");
            entity.Property(e => e.AddedAt).HasDefaultValueSql("GETDATE()");

            entity.HasOne(e => e.Appointment)
                  .WithMany()
                  .HasForeignKey(e => e.AppointmentId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.InventoryItem)
                  .WithMany()
                  .HasForeignKey(e => e.InventoryItemId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(e => e.MedicalRecord)
                  .WithMany()
                  .HasForeignKey(e => e.MedicalRecordId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LoginAttempt>(entity =>
        {
            entity.ToTable("LoginAttempts");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.AttemptTime).HasDefaultValueSql("GETDATE()");
            entity.Property(e => e.IPAddress).HasMaxLength(50);
            entity.Property(e => e.UserAgent).HasMaxLength(500);

            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AccountLock>(entity =>
        {
            entity.ToTable("AccountLocks");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Reason).HasMaxLength(200);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("GETDATE()");

            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ============================================
        // СУЩЕСТВУЮЩИЕ ТАБЛИЦЫ
        // ============================================
        modelBuilder.Entity<Animal>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Animals__3214EC0760798F3F");

            entity.ToTable(tb => tb.HasTrigger("trg_Animals_CreateMedicalCard"));

            entity.HasIndex(e => e.OwnerId, "IX_Animals_OwnerId");

            entity.Property(e => e.Breed).HasMaxLength(100);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.Gender).HasMaxLength(10);
            entity.Property(e => e.Name).HasMaxLength(100);
            entity.Property(e => e.Species).HasMaxLength(100);

            entity.HasOne(d => d.Owner).WithMany(p => p.Animals)
                .HasForeignKey(d => d.OwnerId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("FK__Animals__OwnerId__2D27B809");
        });

        modelBuilder.Entity<Appointment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Appointm__3214EC0780CA2177");

            entity.ToTable(tb =>
            {
                tb.HasTrigger("trg_Appointments_PreventDeleteDone");
                tb.HasTrigger("trg_Appointments_StatusLog");
            });

            entity.HasIndex(e => e.ClientId, "IX_Appointments_ClientId");
            entity.HasIndex(e => e.Status, "IX_Appointments_Status");
            entity.HasIndex(e => e.VetId, "IX_Appointments_VetId");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.Status)
                .HasMaxLength(50)
                .HasDefaultValue("waiting");
            entity.Property(e => e.TotalCost).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.PrepaymentAmount).HasColumnType("decimal(10, 2)").HasDefaultValue(0m);
            entity.Property(e => e.PaymentMethod).HasMaxLength(20);
            entity.Property(e => e.ReceiptNumber).HasMaxLength(50);

            entity.HasOne(d => d.Animal).WithMany(p => p.Appointments)
                .HasForeignKey(d => d.AnimalId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Appointme__Anima__403A8C7D");

            entity.HasOne(d => d.Client).WithMany(p => p.AppointmentClients)
                .HasForeignKey(d => d.ClientId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Appointme__Clien__3F466844");

            entity.HasOne(d => d.Service).WithMany(p => p.Appointments)
                .HasForeignKey(d => d.ServiceId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Appointme__Servi__4222D4EF");

            entity.HasOne(d => d.Vet).WithMany(p => p.AppointmentVets)
                .HasForeignKey(d => d.VetId)
                .HasConstraintName("FK__Appointme__VetId__412EB0B6");
        });

        modelBuilder.Entity<Finance>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Finances__3214EC07715F0A66");

            entity.HasIndex(e => e.FinDate, "IX_Finances_Date");

            entity.Property(e => e.Amount).HasColumnType("decimal(12, 2)");
            entity.Property(e => e.Description).HasMaxLength(500);
            entity.Property(e => e.FinDate).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.FinType).HasMaxLength(50);

            entity.HasOne(d => d.Appointment).WithMany(p => p.Finances)
                .HasForeignKey(d => d.AppointmentId)
                .HasConstraintName("FK__Finances__Appoin__534D60F1");

            entity.HasOne(d => d.CreatedByNavigation).WithMany(p => p.Finances)
                .HasForeignKey(d => d.CreatedBy)
                .HasConstraintName("FK__Finances__Create__5441852A");
        });

        modelBuilder.Entity<Inventory>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Inventor__3214EC07DB4B5432");

            entity.ToTable("Inventory");

            entity.Property(e => e.MinQuantity).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.Quantity).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Unit).HasMaxLength(50);
            entity.Property(e => e.UpdatedAt).HasDefaultValueSql("(getdate())");
        });

        modelBuilder.Entity<InventoryMovement>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Inventor__3214EC07F217801D");

            entity.ToTable(tb =>
            {
                tb.HasTrigger("trg_InventoryMovements_UpdateQty");
                tb.HasTrigger("trg_Inventory_CheckNegative");
            });

            entity.Property(e => e.MovDate).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.MovType).HasMaxLength(20);
            entity.Property(e => e.Quantity).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Reason).HasMaxLength(500);

            entity.HasOne(d => d.Item).WithMany(p => p.InventoryMovements)
                .HasForeignKey(d => d.ItemId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Inventory__ItemI__4CA06362");

            entity.HasOne(d => d.User).WithMany(p => p.InventoryMovements)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("FK__Inventory__UserI__4E88ABD4");
        });

        modelBuilder.Entity<MedicalCard>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__MedicalC__3214EC07B688F90A");

            entity.HasIndex(e => e.AnimalId, "UQ__MedicalC__A21A730615507D4B").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Animal).WithOne(p => p.MedicalCard)
                .HasForeignKey<MedicalCard>(d => d.AnimalId)
                .HasConstraintName("FK__MedicalCa__Anima__33D4B598");
        });

        modelBuilder.Entity<MedicalRecord>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__MedicalR__3214EC0743C6C9A0");

            entity.Property(e => e.Diagnosis).HasMaxLength(500);
            entity.Property(e => e.RecordDate).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Card).WithMany(p => p.MedicalRecords)
                .HasForeignKey(d => d.CardId)
                .HasConstraintName("FK__MedicalRe__CardI__37A5467C");

            entity.HasOne(d => d.Vet).WithMany(p => p.MedicalRecords)
                .HasForeignKey(d => d.VetId)
                .HasConstraintName("FK__MedicalRe__VetId__38996AB5");
        });

        modelBuilder.Entity<Service>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Services__3214EC07F8EA4B14");

            entity.Property(e => e.Category).HasMaxLength(100);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.Price).HasColumnType("decimal(10, 2)");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Users__3214EC073AB3C141");

            entity.ToTable(tb => tb.HasTrigger("trg_Users_PreventDeleteActive"));

            entity.HasIndex(e => e.Email, "UQ__Users__A9D10534985E8174").IsUnique();

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.Email).HasMaxLength(150);
            entity.Property(e => e.FullName).HasMaxLength(200);
            entity.Property(e => e.IsActive).HasDefaultValue(true);
            entity.Property(e => e.PasswordHash).HasMaxLength(500);
            entity.Property(e => e.Phone).HasMaxLength(20);
            entity.Property(e => e.Role).HasMaxLength(50);
            entity.Property(e => e.Specialization).HasMaxLength(100);
        });

        modelBuilder.Entity<Vaccination>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Vaccinat__3214EC070FBD3CAF");

            entity.Property(e => e.VaccineName).HasMaxLength(200);

            entity.HasOne(d => d.Card).WithMany(p => p.Vaccinations)
                .HasForeignKey(d => d.CardId)
                .HasConstraintName("FK__Vaccinati__CardI__3C69FB99");
        });

        modelBuilder.Entity<VolunteerActivity>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Voluntee__3214EC0776A68D20");

            entity.ToTable("VolunteerActivity", tb => tb.HasTrigger("trg_VolunteerTask_AutoComplete"));

            entity.Property(e => e.TakenAt).HasDefaultValueSql("(getdate())");

            entity.HasOne(d => d.Task).WithMany(p => p.VolunteerActivities)
                .HasForeignKey(d => d.TaskId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Volunteer__TaskI__60A75C0F");

            entity.HasOne(d => d.Volunteer).WithMany(p => p.VolunteerActivities)
                .HasForeignKey(d => d.VolunteerId)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Volunteer__Volun__619B8048");
        });

        modelBuilder.Entity<VolunteerTask>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PK__Voluntee__3214EC07F64BDE6D");

            entity.HasIndex(e => e.Status, "IX_Tasks_Status");
            entity.HasIndex(e => e.Urgency, "IX_Tasks_Urgency");

            entity.Property(e => e.CreatedAt).HasDefaultValueSql("(getdate())");
            entity.Property(e => e.Status)
                .HasMaxLength(50)
                .HasDefaultValue("open");
            entity.Property(e => e.TaskType).HasMaxLength(100);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Urgency)
                .HasMaxLength(20)
                .HasDefaultValue("Normal");

            entity.HasOne(d => d.Animal).WithMany(p => p.VolunteerTasks)
                .HasForeignKey(d => d.AnimalId)
                .HasConstraintName("FK__Volunteer__Anima__5BE2A6F2");

            entity.HasOne(d => d.CreatedByNavigation).WithMany(p => p.VolunteerTasks)
                .HasForeignKey(d => d.CreatedBy)
                .OnDelete(DeleteBehavior.ClientSetNull)
                .HasConstraintName("FK__Volunteer__Creat__5CD6CB2B");
        });

        modelBuilder.Entity<VolunteerNotification>(entity =>
        {
            entity.ToTable("VolunteerNotifications");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Message).HasMaxLength(500);
            entity.Property(e => e.IsRead).HasDefaultValue(false);
            entity.Property(e => e.CreatedAt).HasDefaultValueSql("GETDATE()");

            entity.HasOne(e => e.Volunteer)
                  .WithMany()
                  .HasForeignKey(e => e.VolunteerId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Task)
                  .WithMany()
                  .HasForeignKey(e => e.TaskId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        // ============================================
        // ПРЕДСТАВЛЕНИЯ (VIEWS)
        // ============================================
        modelBuilder.Entity<VwAppointmentsFull>(entity =>
        {
            entity.HasNoKey().ToView("vw_AppointmentsFull");
            entity.Property(e => e.AnimalBreed).HasMaxLength(100);
            entity.Property(e => e.AnimalName).HasMaxLength(100);
            entity.Property(e => e.AnimalSpecies).HasMaxLength(100);
            entity.Property(e => e.ClientEmail).HasMaxLength(150);
            entity.Property(e => e.ClientName).HasMaxLength(200);
            entity.Property(e => e.ClientPhone).HasMaxLength(20);
            entity.Property(e => e.ServiceCategory).HasMaxLength(100);
            entity.Property(e => e.ServiceName).HasMaxLength(200);
            entity.Property(e => e.ServicePrice).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Status).HasMaxLength(50);
            entity.Property(e => e.TotalCost).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.VetName).HasMaxLength(200);
            entity.Property(e => e.VetSpec).HasMaxLength(100);
        });

        modelBuilder.Entity<VwClientHistory>(entity =>
        {
            entity.HasNoKey().ToView("vw_ClientHistory");
            entity.Property(e => e.AnimalName).HasMaxLength(100);
            entity.Property(e => e.Diagnosis).HasMaxLength(500);
            entity.Property(e => e.ServiceName).HasMaxLength(200);
            entity.Property(e => e.Species).HasMaxLength(100);
            entity.Property(e => e.Status).HasMaxLength(50);
            entity.Property(e => e.TotalCost).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.VetName).HasMaxLength(200);
        });

        modelBuilder.Entity<VwFinanceReport>(entity =>
        {
            entity.HasNoKey().ToView("vw_FinanceReport");
            entity.Property(e => e.AvgAmount).HasColumnType("decimal(38, 6)");
            entity.Property(e => e.FinType).HasMaxLength(50);
            entity.Property(e => e.Period).HasMaxLength(4000);
            entity.Property(e => e.PeriodLabel).HasMaxLength(61);
            entity.Property(e => e.TotalAmount).HasColumnType("decimal(38, 2)");
        });

        modelBuilder.Entity<VwInventoryStatus>(entity =>
        {
            entity.HasNoKey().ToView("vw_InventoryStatus");
            entity.Property(e => e.MinQuantity).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.Name).HasMaxLength(200);
            entity.Property(e => e.Quantity).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.TotalExpense).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.TotalIncome).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.Unit).HasMaxLength(50);
            entity.Property(e => e.WarningStatus).HasMaxLength(20);
        });

        modelBuilder.Entity<VwMedicalCardFull>(entity =>
        {
            entity.HasNoKey().ToView("vw_MedicalCardFull");
            entity.Property(e => e.AnimalName).HasMaxLength(100);
            entity.Property(e => e.Breed).HasMaxLength(100);
            entity.Property(e => e.Diagnosis).HasMaxLength(500);
            entity.Property(e => e.Gender).HasMaxLength(10);
            entity.Property(e => e.OwnerName).HasMaxLength(200);
            entity.Property(e => e.OwnerPhone).HasMaxLength(20);
            entity.Property(e => e.Species).HasMaxLength(100);
            entity.Property(e => e.VetName).HasMaxLength(200);
            entity.Property(e => e.VetSpec).HasMaxLength(100);
        });

        modelBuilder.Entity<VwPopularService>(entity =>
        {
            entity.HasNoKey().ToView("vw_PopularServices");
            entity.Property(e => e.AvgRevenue).HasColumnType("decimal(38, 6)");
            entity.Property(e => e.Category).HasMaxLength(100);
            entity.Property(e => e.CurrentPrice).HasColumnType("decimal(10, 2)");
            entity.Property(e => e.ServiceName).HasMaxLength(200);
            entity.Property(e => e.TotalRevenue).HasColumnType("decimal(38, 2)");
        });

        modelBuilder.Entity<VwVetWorkload>(entity =>
        {
            entity.HasNoKey().ToView("vw_VetWorkload");
            entity.Property(e => e.AvgCost).HasColumnType("decimal(38, 6)");
            entity.Property(e => e.Specialization).HasMaxLength(100);
            entity.Property(e => e.TotalRevenue).HasColumnType("decimal(38, 2)");
            entity.Property(e => e.VetName).HasMaxLength(200);
        });

        modelBuilder.Entity<VwVolunteerTask>(entity =>
        {
            entity.HasNoKey().ToView("vw_VolunteerTasks");
            entity.Property(e => e.AnimalName).HasMaxLength(100);
            entity.Property(e => e.AnimalSpecies).HasMaxLength(100);
            entity.Property(e => e.CreatedByName).HasMaxLength(200);
            entity.Property(e => e.Status).HasMaxLength(50);
            entity.Property(e => e.TaskType).HasMaxLength(100);
            entity.Property(e => e.Title).HasMaxLength(200);
            entity.Property(e => e.Urgency).HasMaxLength(20);
            entity.Property(e => e.VolunteerName).HasMaxLength(200);
            entity.Property(e => e.VolunteerPhone).HasMaxLength(20);
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}