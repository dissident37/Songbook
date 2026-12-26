using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Songbook.Web.Data;
using Songbook.Web.Models;
using Songbook.Web.Auth;
using Songbook.Web.Helpers;
using System.Text.Json;

namespace Songbook.Web.Pages.Songs;

public class DetailsModel : PageModel
{
    private readonly SongbookDbContext _context;

    public DetailsModel(SongbookDbContext context)
    {
        _context = context;
    }

    public Song? Song { get; set; }
    public bool IsAdmin => User.IsInRole("Admin");
    public List<string> SongChordNames { get; set; } = new();

    // Аппликатуры из таблицы в тексте песни; null, если таблицы нет (тогда диаграммы из guitar.json)
    public string? VoicingsJson { get; set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        // Sichtbarkeit:
        // - Gast: nur öffentliche Songs
        // - Eingeloggt: öffentliche + eigene private Songs
        var isAuthenticated = User.Identity?.IsAuthenticated == true;
        var myProfileId = isAuthenticated ? User.GetProfileId() : (int?)null;

        var query = _context.Songs
            .Include(s => s.Artist)
            .Include(s => s.CreatedByUser)
            .Where(s => s.Id == id);

        if (!IsAdmin)
        {
            query = query.Where(s =>
                !s.IsHiddenByAdmin &&
                (s.IsPublic || (isAuthenticated && s.CreatedByUserId == myProfileId)));
        }

        Song = await query.FirstOrDefaultAsync();

        if (Song == null)
            return NotFound();

        var voicings = ChordMarkup.ParseVoicings(Song.Content);
        if (voicings.Count > 0)
        {
            SongChordNames = voicings.Select(v => v.Key).ToList();
            // Стандартный энкодер экранирует <, > и &, поэтому JSON безопасен внутри <script>
            VoicingsJson = JsonSerializer.Serialize(
                voicings.ToDictionary(v => v.Key, v => v.Value), JsonOptions);
        }
        else
        {
            SongChordNames = ChordMarkup.FindChordNames(Song.Content);
        }

        return Page();
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public IHtmlContent RenderContent() =>
        Song == null ? HtmlString.Empty : new HtmlString(ChordMarkup.Render(Song.Content));
}
