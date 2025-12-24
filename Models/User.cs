using System.ComponentModel.DataAnnotations;

namespace YourMvcProject.Models
{
    public class User
    {
        public int Id { get; set; }

        [Required, StringLength(80)]
        public string Name { get; set; } = "";

        [Required, EmailAddress, StringLength(120)]
        public string Email { get; set; } = "";

        [Required]
        public string PasswordHash { get; set; } = "";
        public string Role { get; set; } = "User";
    }
}