using System.ComponentModel.DataAnnotations;

namespace YourMvcProject.Models
{
    public enum TaskStatus { Todo = 0, InProgress = 1, Done = 2 }

    public class AppTask
    {
        public int Id { get; set; }

        [Required, StringLength(80)]
        public string Title { get; set; } = "";

        [StringLength(400)]
        public string? Description { get; set; }

        [Required, StringLength(40)]
        public string Category { get; set; } = "General";

        [Required]
        public TaskStatus Status { get; set; } = TaskStatus.Todo;

        [DataType(DataType.Date)]
        public DateOnly? DueDate { get; set; }

        [DataType(DataType.Time)]
        public TimeOnly? DueTime { get; set; }

        
        public int OwnerId { get; set; }
        public User? Owner { get; set; }
        public List<Attachment> Attachments { get; set; } = new();
    }
}