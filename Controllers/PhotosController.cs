using CarReliability.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CarReliability.Controllers;

/// <summary>US21: показва снимка от отзив (снимките са в базата данни).</summary>
public class PhotosController : Controller
{
    private readonly ApplicationDbContext _context;

    public PhotosController(ApplicationDbContext context)
    {
        _context = context;
    }

    [HttpGet("/Photos/{id:int}")]
    [ResponseCache(Duration = 86400, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Show(int id)
    {
        var photo = await _context.EntryPhotos.Where(p => p.Id == id)
            .Select(p => new { p.Data, p.ContentType }).FirstOrDefaultAsync();
        if (photo == null) return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(photo.Data, photo.ContentType);
    }
}
