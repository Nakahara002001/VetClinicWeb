using System.Net;
using System.Net.Mail;

namespace VetClinicWeb.Services
{
    public class EmailService
    {
        private readonly IConfiguration _config;
        private readonly ILogger<EmailService> _logger;

        public EmailService(IConfiguration config, ILogger<EmailService> logger)
        {
            _config = config;
            _logger = logger;
        }

        // ─── Уведомление врачу о новой записи ────────────────────────────────────
        public async Task SendVetNewAppointmentAsync(
            string vetEmail, string vetName,
            string clientName, string animalName,
            string serviceName, DateTime appointDate)
        {
            var subject = "Новая запись к вам — Империя животных";
            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#2E8B57,#3CB371);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>🐾</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Новая запись к вам, {vetName}!</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>
        Клиент записался к вам на приём. Подробности:
      </p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:24px;'>
        <tr><td style='padding:8px 12px;background:#f0faf4;border-radius:8px 8px 0 0;color:#888;font-size:13px;'>Клиент</td>
            <td style='padding:8px 12px;background:#f0faf4;border-radius:8px 8px 0 0;font-weight:600;'>{clientName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;'>Питомец</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;'>{animalName}</td></tr>
        <tr><td style='padding:8px 12px;background:#f0faf4;color:#888;font-size:13px;border-top:1px solid #eee;'>Услуга</td>
            <td style='padding:8px 12px;background:#f0faf4;font-weight:600;border-top:1px solid #eee;'>{serviceName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>Дата и время</td>
            <td style='padding:8px 12px;font-weight:600;color:#2E8B57;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>{appointDate:dd.MM.yyyy HH:mm}</td></tr>
      </table>
      <p style='color:#888;font-size:13px;'>Войдите в систему, чтобы просмотреть подробности и изменить статус приёма.</p>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(vetEmail, subject, body);
        }

        // ─── Уведомление клиенту о просроченной записи ───────────────────────────
        public async Task SendClientOverdueNotificationAsync(
            string clientEmail, string clientName,
            string animalName, string serviceName, DateTime appointDate)
        {
            var subject = "Ваша запись требует внимания — Империя животных";
            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#e67e22,#f39c12);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>⚠️</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Здравствуйте, {clientName}!</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>
        Время вашей записи уже прошло, но врач ещё не успел обработать её.
        Пожалуйста, <strong>перенесите или отмените запись</strong>, чтобы освободить место другим клиентам.
      </p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:24px;'>
        <tr><td style='padding:8px 12px;background:#fff8f0;border-radius:8px 8px 0 0;color:#888;font-size:13px;'>Питомец</td>
            <td style='padding:8px 12px;background:#fff8f0;border-radius:8px 8px 0 0;font-weight:600;'>{animalName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;'>Услуга</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;'>{serviceName}</td></tr>
        <tr><td style='padding:8px 12px;background:#fff8f0;color:#888;font-size:13px;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>Запланированное время</td>
            <td style='padding:8px 12px;background:#fff8f0;font-weight:600;color:#e67e22;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>{appointDate:dd.MM.yyyy HH:mm}</td></tr>
      </table>
      <div style='background:#fff3cd;border-left:4px solid #f39c12;border-radius:8px;padding:14px 16px;margin-bottom:20px;'>
        <p style='color:#856404;font-size:14px;margin:0;'>
          Войдите в личный кабинет и выберите новое удобное время или отмените запись.
        </p>
      </div>
      <p style='color:#888;font-size:13px;'>Если у вас возникли вопросы, позвоните нам: <strong>+996 707 826 956</strong></p>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(clientEmail, subject, body);
        }

        // ─── Подтверждение клиенту: запись создана ───────────────────────────────
        public async Task SendClientBookingConfirmationAsync(
            string clientEmail, string clientName,
            string animalName, string serviceName,
            DateTime appointDate, string? vetName = null)
        {
            var subject = "✅ Запись подтверждена — Империя животных";
            var vetRow = !string.IsNullOrWhiteSpace(vetName)
                ? $"<tr><td style='padding:8px 12px;background:#f0faf4;color:#888;font-size:13px;border-top:1px solid #eee;'>Врач</td><td style='padding:8px 12px;background:#f0faf4;font-weight:600;border-top:1px solid #eee;'>{vetName}</td></tr>"
                : "<tr><td style='padding:8px 12px;background:#f0faf4;color:#888;font-size:13px;border-top:1px solid #eee;'>Врач</td><td style='padding:8px 12px;background:#f0faf4;font-weight:600;border-top:1px solid #eee;'>Любой доступный врач</td></tr>";

            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#ff6b6b,#ffd166);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>✅</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Здравствуйте, {clientName}!</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>
        Ваша запись на приём <strong>успешно создана</strong>. Ждём вас!
      </p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:24px;'>
        <tr><td style='padding:8px 12px;background:#f0faf4;border-radius:8px 8px 0 0;color:#888;font-size:13px;'>Питомец</td>
            <td style='padding:8px 12px;background:#f0faf4;font-weight:600;'>{animalName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;'>Услуга</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;'>{serviceName}</td></tr>
        {vetRow}
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>Дата и время</td>
            <td style='padding:8px 12px;font-weight:600;color:#ff6b6b;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>{appointDate:dd.MM.yyyy HH:mm}</td></tr>
      </table>
      <div style='background:#fff8f0;border-left:4px solid #ffd166;border-radius:8px;padding:14px 16px;margin-bottom:20px;'>
        <p style='color:#7a5e00;font-size:14px;margin:0;'>
          📍 Пожалуйста, приходите за 5–10 минут до начала приёма.<br>
          Оплата производится в клинике после приёма.
        </p>
      </div>
      <p style='color:#888;font-size:13px;'>По вопросам: <strong>+996 707 826 956</strong></p>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(clientEmail, subject, body);
        }

        // ─── Подтверждение врачу: вы отменили запись ─────────────────────────────
        public async Task SendVetCancellationConfirmationAsync(
            string vetEmail, string vetName,
            string clientName, string animalName,
            string serviceName, DateTime appointDate,
            string cancelReason)
        {
            var subject = "Вы отменили запись — Империя животных";
            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#718096,#4a5568);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>🚫</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Доктор {vetName}, запись отменена</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>
        Вы отменили следующую запись. Клиент уведомлён по email.
      </p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:20px;'>
        <tr><td style='padding:8px 12px;background:#f7fafc;border-radius:8px 8px 0 0;color:#888;font-size:13px;'>Клиент</td>
            <td style='padding:8px 12px;background:#f7fafc;font-weight:600;'>{clientName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;'>Питомец</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;'>{animalName}</td></tr>
        <tr><td style='padding:8px 12px;background:#f7fafc;color:#888;font-size:13px;border-top:1px solid #eee;'>Услуга</td>
            <td style='padding:8px 12px;background:#f7fafc;font-weight:600;border-top:1px solid #eee;'>{serviceName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>Дата</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>{appointDate:dd.MM.yyyy HH:mm}</td></tr>
      </table>
      <div style='background:#f7fafc;border-left:4px solid #718096;border-radius:8px;padding:14px 16px;'>
        <div style='font-size:12px;color:#999;margin-bottom:4px;text-transform:uppercase;letter-spacing:.5px;'>Указанная причина</div>
        <p style='color:#2d3748;font-size:14px;margin:0;font-weight:600;'>{cancelReason}</p>
      </div>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(vetEmail, subject, body);
        }

        // ─── Уведомление клиенту: запись отменена ────────────────────────────────
        public async Task SendClientAppointmentCancelledAsync(
            string clientEmail, string clientName,
            string animalName, string serviceName,
            DateTime appointDate, string cancelledBy,
            string? cancelReason = null)
        {
            var subject = "Ваша запись отменена — Империя животных";
            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#e53e3e,#fc8181);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>❌</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Здравствуйте, {clientName}!</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>
        К сожалению, ваша запись на приём была <strong>отменена</strong> ({cancelledBy}).
      </p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:24px;'>
        <tr><td style='padding:8px 12px;background:#fff5f5;border-radius:8px 8px 0 0;color:#888;font-size:13px;'>Питомец</td>
            <td style='padding:8px 12px;background:#fff5f5;font-weight:600;'>{animalName}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;'>Услуга</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;'>{serviceName}</td></tr>
        <tr><td style='padding:8px 12px;background:#fff5f5;color:#888;font-size:13px;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>Дата записи</td>
            <td style='padding:8px 12px;background:#fff5f5;font-weight:600;color:#e53e3e;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>{appointDate:dd.MM.yyyy HH:mm}</td></tr>
      </table>
      {(string.IsNullOrWhiteSpace(cancelReason) ? "" : $@"
      <div style='background:#fff5f5;border-left:4px solid #e53e3e;border-radius:8px;padding:14px 16px;margin-bottom:16px;'>
        <div style='font-size:12px;color:#999;margin-bottom:4px;text-transform:uppercase;letter-spacing:.5px;'>Причина отмены</div>
        <p style='color:#c53030;font-size:14px;margin:0;font-weight:600;'>{cancelReason}</p>
      </div>")}
      <div style='background:#fff5f5;border-left:4px solid #e53e3e;border-radius:8px;padding:14px 16px;margin-bottom:20px;'>
        <p style='color:#c53030;font-size:14px;margin:0;'>
          Вы можете записаться снова в личном кабинете в удобное время.
        </p>
      </div>
      <p style='color:#888;font-size:13px;'>Если у вас возникли вопросы: <strong>+996 707 826 956</strong></p>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(clientEmail, subject, body);
        }

        // ─── Уведомление клиенту: статус волонтёрского запроса изменён ───────────
        public async Task SendClientVolunteerTaskUpdateAsync(
            string clientEmail, string clientName,
            string taskTitle, string newStatus)
        {
            string emoji = newStatus switch {
                "В процессе" => "🙌",
                "Завершена"  => "✅",
                "Отменена"   => "❌",
                _            => "ℹ️"
            };
            string statusText = newStatus switch {
                "В процессе" => "Волонтёр взялся за выполнение вашего запроса",
                "Завершена"  => "Ваш волонтёрский запрос выполнен",
                "Отменена"   => "Ваш волонтёрский запрос был отменён",
                _            => $"Статус запроса изменён: {newStatus}"
            };
            string accent = newStatus switch {
                "В процессе" => "#3182ce",
                "Завершена"  => "#2E8B57",
                "Отменена"   => "#e53e3e",
                _            => "#718096"
            };

            var subject = $"{emoji} {statusText} — Империя животных";
            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,{accent},{accent}cc);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>{emoji}</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Здравствуйте, {clientName}!</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>{statusText}.</p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:24px;'>
        <tr><td style='padding:8px 12px;background:#f7fafc;border-radius:8px;color:#888;font-size:13px;'>Запрос</td>
            <td style='padding:8px 12px;background:#f7fafc;font-weight:600;'>{taskTitle}</td></tr>
      </table>
      <p style='color:#888;font-size:13px;'>Подробности — в личном кабинете в разделе «Волонтёры».</p>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(clientEmail, subject, body);
        }

        // ─── Уведомление волонтёру о новой задаче от клиента ────────────────────────
        public async Task SendVolunteerNewTaskAsync(
            string volEmail, string volName,
            string taskTitle, string clientName,
            string taskType, string urgency)
        {
            string urgencyColor = urgency switch {
                "Критическая" => "#dc2626",
                "Высокая"     => "#c2410c",
                "Средняя"     => "#b45309",
                _             => "#64748b"
            };
            var subject = "🐾 Новый волонтёрский запрос — Империя животных";
            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#f59e0b,#fbbf24);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>🐾</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Новый запрос на помощь</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Здравствуйте, {volName}!</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 20px;'>
        Клиент оставил новый волонтёрский запрос. Войдите в кабинет и возьмите задачу, если можете помочь.
      </p>
      <table style='width:100%;border-collapse:collapse;margin-bottom:24px;'>
        <tr><td style='padding:8px 12px;background:#fffbeb;border-radius:8px 8px 0 0;color:#888;font-size:13px;'>Название</td>
            <td style='padding:8px 12px;background:#fffbeb;font-weight:600;'>{taskTitle}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;'>Тип задачи</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;'>{taskType}</td></tr>
        <tr><td style='padding:8px 12px;background:#fffbeb;color:#888;font-size:13px;border-top:1px solid #eee;'>Срочность</td>
            <td style='padding:8px 12px;background:#fffbeb;font-weight:700;color:{urgencyColor};border-top:1px solid #eee;'>{urgency}</td></tr>
        <tr><td style='padding:8px 12px;color:#888;font-size:13px;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>Клиент</td>
            <td style='padding:8px 12px;font-weight:600;border-top:1px solid #eee;border-radius:0 0 8px 8px;'>{clientName}</td></tr>
      </table>
      <div style='background:#fffbeb;border-left:4px solid #f59e0b;border-radius:8px;padding:14px 16px;margin-bottom:20px;'>
        <p style='color:#92400e;font-size:14px;margin:0;'>
          Войдите в личный кабинет волонтёра, чтобы принять задачу.
        </p>
      </div>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";
            await SendEmailAsync(volEmail, subject, body);
        }

        // ─── Сброс пароля ─────────────────────────────────────────────────────────
        public async Task SendPasswordResetCodeAsync(string toEmail, string code)
        {
            var subject = "Восстановление пароля — Империя животных";

            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'></head>
<body style='font-family:Inter,Arial,sans-serif;background:#f4f4f4;margin:0;padding:20px;'>
  <div style='max-width:520px;margin:0 auto;background:#fff;border-radius:16px;overflow:hidden;box-shadow:0 4px 20px rgba(0,0,0,0.08);'>
    <div style='background:linear-gradient(135deg,#2E8B57,#3CB371);padding:30px;text-align:center;'>
      <div style='font-size:40px;'>🐾</div>
      <h1 style='color:#fff;margin:10px 0 0;font-size:22px;font-weight:700;'>Империя животных</h1>
    </div>
    <div style='padding:35px 40px;'>
      <h2 style='color:#333;margin:0 0 12px;font-size:20px;'>Восстановление пароля</h2>
      <p style='color:#555;font-size:15px;line-height:1.6;margin:0 0 24px;'>
        Вы запросили сброс пароля. Используйте код ниже — он действует <strong>15 минут</strong>.
      </p>
      <div style='background:#f0faf4;border:2px dashed #3CB371;border-radius:12px;padding:20px;text-align:center;margin-bottom:24px;'>
        <div style='font-size:13px;color:#888;margin-bottom:6px;letter-spacing:1px;text-transform:uppercase;'>Код подтверждения</div>
        <div style='font-size:42px;font-weight:700;color:#2E8B57;letter-spacing:8px;'>{code}</div>
      </div>
      <p style='color:#888;font-size:13px;line-height:1.6;margin:0;'>
        Если вы не запрашивали восстановление пароля — просто проигнорируйте это письмо.<br>
        Ваш пароль остаётся прежним.
      </p>
    </div>
    <div style='background:#f9f9f9;padding:16px 40px;text-align:center;border-top:1px solid #eee;'>
      <p style='color:#bbb;font-size:12px;margin:0;'>© 2026 Империя животных — Забота о ваших питомцах</p>
    </div>
  </div>
</body>
</html>";

            await SendEmailAsync(toEmail, subject, body);
        }

        // ─── Квитанция об оплате картой ──────────────────────────────────────────
        public async Task SendPaymentReceiptAsync(
            string clientEmail, string clientName,
            string receiptNumber, decimal amount,
            string serviceName, DateTime appointDate)
        {
            var txDate  = DateTime.Now.ToString("dd.MM.yyyy");
            var txTime  = DateTime.Now.ToString("HH:mm:ss");
            var subject = $"Чек об оплате № {receiptNumber}";

            // Генерируем «штрихкод» — псевдо-полосы разной ширины на основе символов номера
            var barcodeSeed  = receiptNumber.GetHashCode();
            var rng          = new Random(barcodeSeed);
            var barcodeHtml  = new System.Text.StringBuilder();
            for (int i = 0; i < 48; i++)
            {
                int w = rng.Next(1, 4);
                int h = rng.Next(22, 44);
                int gap = rng.Next(0, 2) == 0 ? 1 : 2;
                barcodeHtml.Append(
                    $"<span style='display:inline-block;width:{w}px;height:{h}px;" +
                    $"background:#111;margin-right:{gap}px;vertical-align:bottom;'></span>");
            }

            var body = $@"
<!DOCTYPE html>
<html lang='ru'>
<head><meta charset='utf-8'><title>Чек об оплате</title></head>
<body style='margin:0;padding:30px 0;background:#e8e8e8;font-family:""Courier New"",Courier,monospace;'>

  <table width='100%' cellpadding='0' cellspacing='0'>
    <tr><td align='center'>

  <!-- Обёртка чека -->
  <table width='420' cellpadding='0' cellspacing='0'
         style='background:#fff;border-radius:4px;
                box-shadow:0 4px 24px rgba(0,0,0,.18);
                overflow:hidden;'>

    <!-- ── Шапка ── -->
    <tr>
      <td style='background:#111;padding:28px 36px 22px;text-align:center;'>
        <div style='font-size:11px;color:#aaa;letter-spacing:3px;text-transform:uppercase;margin-bottom:6px;'>
          Ветеринарная клиника
        </div>
        <div style='font-size:24px;font-weight:700;color:#fff;letter-spacing:1px;'>
          🐾 ИМПЕРИЯ ЖИВОТНЫХ
        </div>
        <div style='font-size:11px;color:#888;margin-top:6px;letter-spacing:1px;'>
          г. Бишкек · +996 707 826 956
        </div>
      </td>
    </tr>

    <!-- ── Метка ЧЕКА ── -->
    <tr>
      <td style='background:#1a1a1a;padding:10px 36px;text-align:center;
                 border-top:2px dashed #333;border-bottom:2px dashed #333;'>
        <span style='font-size:12px;color:#f59e0b;letter-spacing:4px;text-transform:uppercase;
                     font-weight:700;'>
          ★ &nbsp; КА СС О В Ы Й &nbsp; Ч Е К &nbsp; ★
        </span>
      </td>
    </tr>

    <!-- ── Дата и номер ── -->
    <tr>
      <td style='padding:20px 36px 0;'>
        <table width='100%' cellpadding='0' cellspacing='0'>
          <tr>
            <td style='font-size:12px;color:#666;'>Дата:</td>
            <td align='right' style='font-size:12px;color:#222;font-weight:600;'>{txDate}</td>
          </tr>
          <tr>
            <td style='font-size:12px;color:#666;padding-top:4px;'>Время:</td>
            <td align='right' style='font-size:12px;color:#222;font-weight:600;padding-top:4px;'>{txTime}</td>
          </tr>
          <tr>
            <td style='font-size:12px;color:#666;padding-top:4px;'>Кассир:</td>
            <td align='right' style='font-size:12px;color:#222;font-weight:600;padding-top:4px;'>Онлайн-касса</td>
          </tr>
        </table>
      </td>
    </tr>

    <!-- ── Разделитель ── -->
    <tr>
      <td style='padding:16px 36px 0;'>
        <div style='border-top:1px dashed #ccc;'></div>
      </td>
    </tr>

    <!-- ── Покупатель ── -->
    <tr>
      <td style='padding:14px 36px 0;'>
        <div style='font-size:11px;color:#999;text-transform:uppercase;letter-spacing:1px;margin-bottom:4px;'>
          Покупатель
        </div>
        <div style='font-size:13px;color:#222;font-weight:600;'>{clientName}</div>
      </td>
    </tr>

    <!-- ── Разделитель ── -->
    <tr>
      <td style='padding:14px 36px 0;'>
        <div style='border-top:1px dashed #ccc;'></div>
      </td>
    </tr>

    <!-- ── Товары / услуги ── -->
    <tr>
      <td style='padding:14px 36px 0;'>
        <div style='font-size:11px;color:#999;text-transform:uppercase;letter-spacing:1px;margin-bottom:10px;'>
          Перечень услуг
        </div>
        <table width='100%' cellpadding='0' cellspacing='0'>
          <tr>
            <td style='font-size:13px;color:#222;padding-bottom:4px;'>{serviceName}</td>
            <td align='right' style='font-size:13px;color:#222;font-weight:700;padding-bottom:4px;white-space:nowrap;'>
              {amount:N0} сом
            </td>
          </tr>
          <tr>
            <td style='font-size:11px;color:#999;'>Предоплата / депозит</td>
            <td></td>
          </tr>
        </table>
      </td>
    </tr>

    <!-- ── Разделитель двойной ── -->
    <tr>
      <td style='padding:16px 36px 0;'>
        <div style='border-top:2px solid #222;padding-top:4px;border-bottom:2px solid #222;height:2px;'></div>
      </td>
    </tr>

    <!-- ── ИТОГО ── -->
    <tr>
      <td style='padding:14px 36px;'>
        <table width='100%' cellpadding='0' cellspacing='0'>
          <tr>
            <td style='font-size:16px;font-weight:700;color:#111;text-transform:uppercase;letter-spacing:1px;'>
              ИТОГО:
            </td>
            <td align='right' style='font-size:22px;font-weight:700;color:#111;'>
              {amount:N0} <span style='font-size:14px;'>СОМ</span>
            </td>
          </tr>
        </table>
      </td>
    </tr>

    <!-- ── Разделитель ── -->
    <tr>
      <td style='padding:0 36px;'>
        <div style='border-top:1px dashed #ccc;'></div>
      </td>
    </tr>

    <!-- ── Детали оплаты ── -->
    <tr>
      <td style='padding:14px 36px 0;'>
        <table width='100%' cellpadding='0' cellspacing='0'>
          <tr>
            <td style='font-size:12px;color:#666;padding-bottom:6px;'>Способ оплаты:</td>
            <td align='right' style='font-size:12px;color:#222;font-weight:600;padding-bottom:6px;'>
              💳 Банковская карта
            </td>
          </tr>
          <tr>
            <td style='font-size:12px;color:#666;padding-bottom:6px;'>Статус:</td>
            <td align='right' style='padding-bottom:6px;'>
              <span style='background:#dcfce7;color:#15803d;font-size:11px;font-weight:700;
                           padding:3px 10px;border-radius:4px;letter-spacing:.5px;'>
                ✓ ОПЛАЧЕНО
              </span>
            </td>
          </tr>
          <tr>
            <td style='font-size:12px;color:#666;padding-bottom:6px;'>Дата записи:</td>
            <td align='right' style='font-size:12px;color:#222;font-weight:600;padding-bottom:6px;'>
              {appointDate:dd.MM.yyyy HH:mm}
            </td>
          </tr>
        </table>
      </td>
    </tr>

    <!-- ── Разделитель ── -->
    <tr>
      <td style='padding:14px 36px 0;'>
        <div style='border-top:1px dashed #ccc;'></div>
      </td>
    </tr>

    <!-- ── Номер чека / штрихкод ── -->
    <tr>
      <td style='padding:18px 36px;text-align:center;'>
        <div style='font-size:10px;color:#aaa;letter-spacing:1px;text-transform:uppercase;margin-bottom:8px;'>
          Номер чека
        </div>
        <div style='font-family:""Courier New"",monospace;font-size:17px;font-weight:700;
                    color:#111;letter-spacing:3px;background:#f5f5f5;
                    border:1px solid #ddd;border-radius:4px;padding:10px 16px;
                    display:inline-block;'>
          {receiptNumber}
        </div>
        <!-- Имитация штрихкода -->
        <div style='margin-top:14px;line-height:0;text-align:center;'>
          {barcodeHtml}
        </div>
        <div style='font-size:10px;color:#bbb;letter-spacing:4px;margin-top:8px;'>
          {string.Join(" ", receiptNumber.Replace("-","").ToCharArray())}
        </div>
      </td>
    </tr>

    <!-- ── Зигзаг низ чека ── -->
    <tr>
      <td style='padding:0;'>
        <div style='background:repeating-linear-gradient(
              -45deg,
              #fff 0px, #fff 6px,
              #e8e8e8 6px, #e8e8e8 8px
            );height:12px;'></div>
      </td>
    </tr>

    <!-- ── Подвал ── -->
    <tr>
      <td style='background:#fafafa;padding:18px 36px;text-align:center;
                 border-top:1px dashed #ddd;'>
        <p style='font-size:12px;color:#888;margin:0 0 4px;'>
          Спасибо за доверие! Ждём вас в клинике.
        </p>
        <p style='font-size:11px;color:#bbb;margin:0;'>
          © 2026 Империя животных · Сохраните этот чек
        </p>
      </td>
    </tr>

  </table>
  <!-- /чек -->

    </td></tr>
  </table>

</body>
</html>";
            await SendEmailAsync(clientEmail, subject, body);
        }

        private async Task SendEmailAsync(string to, string subject, string body)
        {
            var smtpServer   = _config["EmailSettings:SmtpServer"]!;
            var smtpPort     = int.Parse(_config["EmailSettings:SmtpPort"]!);
            var senderEmail  = _config["EmailSettings:SenderEmail"]!;
            var senderPass   = _config["EmailSettings:SenderPassword"]!;
            var enableSsl    = bool.Parse(_config["EmailSettings:EnableSsl"]!);

            using var client = new SmtpClient(smtpServer, smtpPort)
            {
                Credentials = new NetworkCredential(senderEmail, senderPass),
                EnableSsl   = enableSsl
            };

            using var message = new MailMessage
            {
                From       = new MailAddress(senderEmail, "Империя животных"),
                Subject    = subject,
                Body       = body,
                IsBodyHtml = true
            };
            message.To.Add(to);

            try
            {
                await client.SendMailAsync(message);
                _logger.LogInformation("Email отправлен на {Email}", to);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Ошибка отправки email на {Email}", to);
                throw; // пробрасываем, чтобы контроллер мог показать ошибку
            }
        }
    }
}
