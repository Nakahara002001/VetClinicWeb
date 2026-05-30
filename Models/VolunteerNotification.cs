namespace VetClinicWeb.Models;

public class VolunteerNotification
{
    public int Id { get; set; }
    public int VolunteerId { get; set; }
    public int TaskId { get; set; }
    public string Message { get; set; } = null!;
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
    public virtual User Volunteer { get; set; } = null!;
    public virtual VolunteerTask Task { get; set; } = null!;
}
