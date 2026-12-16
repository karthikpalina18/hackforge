using System.ComponentModel.DataAnnotations;

namespace HackForge.Models;
public class Score
{
    public int Id { get; set; }
    public int JudgingId { get; set; }
    public Judging? Judging { get; set; }
    public int CriteriaId { get; set; }
    public Criteria? Criteria { get; set; }
    public decimal Value { get; set; }
}
