using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using VetClinicWeb.Data;
using VetClinicWeb.Services;
using VetClinicWeb.Models;

var builder = WebApplication.CreateBuilder(args);

// ���������� ������������ � ���������������
builder.Services.AddControllersWithViews();

// ����������� � ���� ������
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// ���������� ������� �������������� (��� Identity, ���������� ���� ������� Users)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";
        options.ExpireTimeSpan = TimeSpan.FromDays(7);
    });

builder.Services.AddAuthorization();

// Email-сервис и кэш для хранения кодов восстановления
builder.Services.AddMemoryCache();
builder.Services.AddScoped<EmailService>();

// Фоновый сервис: уведомления о просроченных записях
builder.Services.AddHostedService<OverdueAppointmentService>();

// Сессия нужна для TempData (восстановление пароля и flash-сообщения)
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

// Создаём таблицу AppointmentMedicines если её ещё нет (без миграций)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
    db.Database.ExecuteSqlRaw(@"
        -- Создаём таблицу если её нет
        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_NAME = 'AppointmentMedicines'
        )
        BEGIN
            CREATE TABLE AppointmentMedicines (
                Id              INT IDENTITY(1,1) PRIMARY KEY,
                AppointmentId   INT            NOT NULL
                    REFERENCES Appointments(Id) ON DELETE CASCADE,
                InventoryItemId INT            NOT NULL
                    REFERENCES Inventory(Id),
                MedicalRecordId INT            NULL
                    REFERENCES MedicalRecords(Id) ON DELETE SET NULL,
                Quantity        DECIMAL(10,2)  NOT NULL,
                AddedAt         DATETIME       NOT NULL DEFAULT GETDATE()
            )
        END
        ELSE
        BEGIN
            -- Добавляем колонку MedicalRecordId если её ещё нет
            IF NOT EXISTS (
                SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
                WHERE TABLE_NAME = 'AppointmentMedicines'
                  AND COLUMN_NAME = 'MedicalRecordId'
            )
            BEGIN
                ALTER TABLE AppointmentMedicines
                    ADD MedicalRecordId INT NULL
                        REFERENCES MedicalRecords(Id) ON DELETE SET NULL
            END
        END
    ");

    // Таблица уведомлений волонтёров
    db.Database.ExecuteSqlRaw(@"
        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.TABLES
            WHERE TABLE_NAME = 'VolunteerNotifications'
        )
        BEGIN
            CREATE TABLE VolunteerNotifications (
                Id          INT IDENTITY(1,1) PRIMARY KEY,
                VolunteerId INT           NOT NULL
                    REFERENCES Users(Id) ON DELETE CASCADE,
                TaskId      INT           NOT NULL
                    REFERENCES VolunteerTasks(Id) ON DELETE CASCADE,
                Message     NVARCHAR(500) NOT NULL,
                IsRead      BIT           NOT NULL DEFAULT 0,
                CreatedAt   DATETIME      NOT NULL DEFAULT GETDATE()
            )
        END
    ");

    // Предоплата при записи на приём
    db.Database.ExecuteSqlRaw(@"
        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = 'Appointments' AND COLUMN_NAME = 'PrepaymentAmount'
        )
        BEGIN
            ALTER TABLE Appointments ADD PrepaymentAmount DECIMAL(10,2) NOT NULL DEFAULT 0
        END
    ");

    // Способ оплаты и номер квитанции
    db.Database.ExecuteSqlRaw(@"
        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = 'Appointments' AND COLUMN_NAME = 'PaymentMethod'
        )
        BEGIN
            ALTER TABLE Appointments ADD PaymentMethod NVARCHAR(20) NULL
        END

        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = 'Appointments' AND COLUMN_NAME = 'ReceiptNumber'
        )
        BEGIN
            ALTER TABLE Appointments ADD ReceiptNumber NVARCHAR(50) NULL
        END
    ");

    // Поля для отчёта волонтёра при завершении задачи
    db.Database.ExecuteSqlRaw(@"
        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = 'VolunteerActivity' AND COLUMN_NAME = 'ReportText'
        )
        BEGIN
            ALTER TABLE VolunteerActivity ADD ReportText NVARCHAR(MAX) NULL
        END

        IF NOT EXISTS (
            SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
            WHERE TABLE_NAME = 'VolunteerActivity' AND COLUMN_NAME = 'ReportFilePath'
        )
        BEGIN
            ALTER TABLE VolunteerActivity ADD ReportFilePath NVARCHAR(500) NULL
        END
    ");
}

// ��������� ��������� HTTP
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();
app.UseSession();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();