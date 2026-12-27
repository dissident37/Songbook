using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Songbook.Web.Auth;
using Songbook.Web.Data;
using Songbook.Web.Models;

namespace Songbook.Web.Pages.My;

/// <summary>Личная страница: песни, которые человек добавил сам, и его песенник (сохранённые песни).</summary>
[Authorize]
public class IndexModel : PageModel
{
    public const int MaxNameLength = 40;

    private readonly SongbookDbContext _context;

    public IndexModel(SongbookDbContext context)
    {
        _context = context;
    }

    // "saved" — вкладка сохранённых песен, иначе — добавленные мной
    [BindProperty(SupportsGet = true)]
    public string? Tab { get; set; }

    public bool ShowSaved => Tab == "saved";

    public string? PublicName { get; set; }
    public bool NameInvalid { get; set; }
    public List<Song> OwnSongs { get; set; } = [];
    public List<Song> SavedSongs { get; set; } = [];

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostNameAsync(string? name)
    {
        name = name?.Trim() ?? "";

        // С «@» имя похоже на email, а его мы другим не показываем (см. User.PublicName)
        if (name.Length is 0 or > MaxNameLength || name.Contains('@'))
        {
            await LoadAsync();
            PublicName = name;
            NameInvalid = true;
            return Page();
        }

        var myProfileId = User.GetProfileId();
        var profile = await _context.Users.FirstOrDefaultAsync(u => u.Id == myProfileId);
        if (profile == null)
            return NotFound();

        profile.DisplayName = name;
        await _context.SaveChangesAsync();

        return RedirectToPage(new { tab = Tab });
    }

    private async Task LoadAsync()
    {
        var myProfileId = User.GetProfileId();
        var isAdmin = User.IsInRole("Admin");

        var profile = await _context.Users.FirstOrDefaultAsync(u => u.Id == myProfileId);
        PublicName = profile?.PublicName;

        // Свои песни видны владельцу всегда, даже если их скрыл админ
        OwnSongs = await _context.Songs
            .Include(s => s.Artist)
            .Where(s => s.CreatedByUserId == myProfileId)
            .OrderBy(s => s.Title)
            .ToListAsync();

        // Сохранённую песню могли потом скрыть или сделать личной — тогда её не показываем
        SavedSongs = await _context.Songs
            .Include(s => s.Artist)
            .Where(s => s.PlaylistSongs.Any(ps =>
                ps.Playlist.CreatedByUserId == myProfileId &&
                ps.Playlist.Name == Playlist.Favorites))
            .Where(s => isAdmin ||
                (!s.IsHiddenByAdmin && (s.IsPublic || s.CreatedByUserId == myProfileId)))
            .OrderBy(s => s.Title)
            .ToListAsync();
    }
}
