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
    public bool CanEdit { get; set; }
    public bool IsSaved { get; set; }
    public List<string> SongChordNames { get; set; } = new();

    // Аппликатуры из таблицы в тексте песни; null, если таблицы нет (тогда диаграммы из guitar.json)
    public string? VoicingsJson { get; set; }

    private IQueryable<Song> VisibleSong(int id)
    {
        // Sichtbarkeit:
        // - Gast: nur öffentliche Songs
        // - Eingeloggt: öffentliche + eigene private Songs
        var isAuthenticated = User.Identity?.IsAuthenticated == true;
        var myProfileId = isAuthenticated ? User.GetProfileId() : (int?)null;

        var query = _context.Songs.Where(s => s.Id == id);

        if (!IsAdmin)
        {
            query = query.Where(s =>
                !s.IsHiddenByAdmin &&
                (s.IsPublic || (isAuthenticated && s.CreatedByUserId == myProfileId)));
        }

        return query;
    }

    // Есть ли эта песня в песеннике текущего пользователя
    private IQueryable<PlaylistSong> SavedEntries(int id)
    {
        var myProfileId = User.GetProfileId();
        return _context.PlaylistSongs.Where(ps =>
            ps.SongId == id &&
            ps.Playlist.CreatedByUserId == myProfileId &&
            ps.Playlist.Name == Playlist.Favorites);
    }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        Song = await VisibleSong(id)
            .Include(s => s.Artist)
            .Include(s => s.CreatedByUser)
            .FirstOrDefaultAsync();

        if (Song == null)
            return NotFound();

        if (User.Identity?.IsAuthenticated == true)
        {
            CanEdit = IsAdmin || Song.CreatedByUserId == User.GetProfileId();
            IsSaved = await SavedEntries(id).AnyAsync();
        }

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

    // Добавить песню в свой песенник (save = true) или убрать из него
    public async Task<IActionResult> OnPostSaveAsync(int id, bool save, bool fromMy = false)
    {
        if (User.Identity?.IsAuthenticated != true)
            return Challenge();

        var entries = await SavedEntries(id).ToListAsync();

        if (!save)
        {
            _context.PlaylistSongs.RemoveRange(entries);
        }
        else if (entries.Count == 0)
        {
            if (!await VisibleSong(id).AnyAsync())
                return NotFound();

            var myProfileId = User.GetProfileId();
            var favorites = await _context.Playlists.FirstOrDefaultAsync(p =>
                p.CreatedByUserId == myProfileId && p.Name == Playlist.Favorites);

            if (favorites == null)
            {
                favorites = new Playlist { Name = Playlist.Favorites, CreatedByUserId = myProfileId };
                _context.Playlists.Add(favorites);
            }

            _context.PlaylistSongs.Add(new PlaylistSong { Playlist = favorites, SongId = id });
        }

        await _context.SaveChangesAsync();
        return fromMy
            ? RedirectToPage("/My/Index", new { tab = "saved" })
            : RedirectToPage(new { id });
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public IHtmlContent RenderContent() =>
        Song == null ? HtmlString.Empty : new HtmlString(ChordMarkup.Render(Song.Content));
}
