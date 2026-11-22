using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;


namespace API.Controllers;

[AllowAnonymous]
public class FallbackController : Controller
{
      // Serves a bundled single-page app when there is one; the deployed API
      // ships without wwwroot, so unknown paths are a plain 404 there.
      public IActionResult Index()
      {
        var index = Path.Combine(Directory.GetCurrentDirectory(), "wwwroot", "index.html");
        return System.IO.File.Exists(index) ? PhysicalFile(index, "text/HTML") : NotFound();
      }
}
