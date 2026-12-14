using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Models;

[Table("event_types", Schema = "public")]
[Index(nameof(Name), IsUnique = true)]
public class EventType
{
    public const string DefaultName = "일반";

    [Key]
    [Column("id")]
    [DatabaseGenerated(DatabaseGeneratedOption.Identity)]
    public long Id { get; set; }

    [Required]
    [Column("name")]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Column("color")]
    [MaxLength(20)]
    public string? Color { get; set; }

    [Column("is_system")]
    public bool IsSystem { get; set; }
}
