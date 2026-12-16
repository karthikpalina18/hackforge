using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Skill
{
    public int Id { get; set; }

    [MaxLength(80)]
    public string Name { get; set; } = "";
}
