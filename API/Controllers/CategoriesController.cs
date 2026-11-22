using Domain;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace API.Controllers;

// Mirrors the frontend's src/database/remote/categories.ts.
public class CategoriesController(AppDbContext context) : BaseApiController
{
    // getCategories
    [HttpGet]
    public async Task<ActionResult<List<Category>>> GetCategories() =>
        await context.Categories.AsNoTracking().ToListAsync();

    // addCategory: the server picks the id and returns it
    [HttpPost]
    public async Task<ActionResult<string>> AddCategory(Category category)
    {
        category.Id = Guid.NewGuid().ToString();
        context.Categories.Add(category);
        await context.SaveChangesAsync();
        return category.Id;
    }

    // setCategory / updateCategory: create or replace under the client's id
    [HttpPut("{id}")]
    public async Task<IActionResult> SetCategory(string id, Category category)
    {
        category.Id = id;
        await context.UpsertAsync(category, id);
        return NoContent();
    }

    // deleteCategory: like deleteDoc, a missing row is not an error
    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCategory(string id)
    {
        await context.Categories.Where(c => c.Id == id).ExecuteDeleteAsync();
        return NoContent();
    }
}
