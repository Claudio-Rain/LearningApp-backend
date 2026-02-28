using Microsoft.AspNetCore.Mvc;
using Persistence;
using Microsoft.EntityFrameworkCore;

namespace API.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CollectionsController : ControllerBase
    {
        private readonly AppDbContext _context;

        public CollectionsController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetCollections()
        {
            var items = await _context.Collections
                .AsNoTracking()
                .Where(c => !c.IsDeleted)
                .ToListAsync();

            return Ok(items);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetCollection(string id)
        {
            var col = await _context.Collections.FindAsync(id);
            if (col == null || col.IsDeleted) return NotFound();
            return Ok(col);
        }

        [HttpPost]
        public async Task<IActionResult> CreateCollection(Collection model)
        {
            model.DateCreated = DateTimeOffset.UtcNow;
            model.DateUpdated = DateTimeOffset.UtcNow;
            _context.Collections.Add(model);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(GetCollection), new { id = model.Id }, model.Id);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateCollection(string id, Collection update)
        {
            var col = await _context.Collections.FindAsync(id);
            if (col == null || col.IsDeleted) return NotFound();

            col.Name = update.Name;
            col.Description = update.Description;
            col.DateUpdated = DateTimeOffset.UtcNow;

            _context.Collections.Update(col);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteCollection(string id)
        {
            var col = await _context.Collections.FindAsync(id);
            if (col == null || col.IsDeleted) return NotFound();

            col.IsDeleted = true;
            col.DateUpdated = DateTimeOffset.UtcNow;
            _context.Collections.Update(col);
            await _context.SaveChangesAsync();
            return NoContent();
        }
    }
}
