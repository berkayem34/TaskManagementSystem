using System.ComponentModel.DataAnnotations;

namespace YourMvcProject.Models
{
    public class Attachment
    {
        public int Id { get; set; }

        public int TaskId { get; set; }
        public AppTask Task { get; set; } = null!;

        
        [Required, StringLength(255)]
        public string OriginalFileName { get; set; } = "";

        [Required, StringLength(500)]
        public string StoragePath { get; set; } = ""; 

        public long FileSize { get; set; }

        public DateTime UploadDate { get; set; } = DateTime.UtcNow;

        
        public int UploaderUserId { get; set; }
    }
}
