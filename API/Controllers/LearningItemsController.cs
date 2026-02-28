using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using Persistence;
using Domain;
using Microsoft.EntityFrameworkCore;
using System.Linq;

namespace API.Controllers
{
    public class LearningItemsController : BaseApiController
    {
        private readonly AppDbContext _context;

        public LearningItemsController(AppDbContext context)
        {
            _context = context;
        }

        [HttpGet]
        public async Task<IActionResult> GetLearningItems([FromQuery] string? collectionId)
        {
            var q = _context.LearningItems.AsNoTracking().Where(li => !li.IsDeleted);
            if (!string.IsNullOrEmpty(collectionId)) q = q.Where(li => li.CollectionId.ToString() == collectionId);
            var items = await q.ToListAsync();
            return Ok(items);
        }

        [HttpGet("{id}")]
        public async Task<IActionResult> GetLearningItem(string id)
        {
            var item = await _context.LearningItems.FindAsync(id);
            if (item == null || item.IsDeleted) return NotFound();
            return Ok(item);
        }

        [HttpPost]
        public async Task<IActionResult> CreateLearningItem(LearningItem model)
        {
            model.DateCreated = DateTimeOffset.UtcNow;
            model.DateUpdated = DateTimeOffset.UtcNow;
            _context.LearningItems.Add(model);
            await _context.SaveChangesAsync();
            return CreatedAtAction(nameof(GetLearningItem), new { id = model.Id }, model.Id);
        }

        [HttpPut("{id}")]
        public async Task<IActionResult> UpdateLearningItem(string id, LearningItem update)
        {
            var item = await _context.LearningItems.FindAsync(id);
            if (item == null || item.IsDeleted) return NotFound();

            item.ContentJson = update.ContentJson;
            item.Type = update.Type;
            item.DateUpdated = DateTimeOffset.UtcNow;

            _context.LearningItems.Update(item);
            await _context.SaveChangesAsync();
            return NoContent();
        }

        [HttpDelete("{id}")]
        public async Task<IActionResult> DeleteLearningItem(string id)
        {
            var item = await _context.LearningItems.FindAsync(id);
            if (item == null || item.IsDeleted) return NotFound();

            item.IsDeleted = true;
            item.DateUpdated = DateTimeOffset.UtcNow;
            _context.LearningItems.Update(item);
            await _context.SaveChangesAsync();
            return NoContent();
        }
    }
}
