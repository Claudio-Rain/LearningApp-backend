using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Persistence;

namespace Infraestructure.Security;

public class IsLearningItemAuthor : IAuthorizationRequirement
{
}

public class IsHostRequirementHandler(AppDbContext dbContext)
    : AuthorizationHandler<IsLearningItemAuthor>
{
    protected override async Task HandleRequirementAsync(
        AuthorizationHandlerContext context,
        IsLearningItemAuthor requirement)
    {
        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId)) return;

        string? learningItemId = null;
        if (context.Resource is AuthorizationFilterContext mvcCtx)
        {
            learningItemId = mvcCtx.RouteData.Values["learningItemId"] as string;
        }
        else if (context.Resource is HttpContext httpCtx)
        {
            learningItemId = httpCtx.Request.RouteValues["learningItemId"] as string;
        }
        if (string.IsNullOrEmpty(learningItemId)) return;

        // var learningItem = await dbContext.LearningItems
        //     .AsNoTracking()
        //     .FirstOrDefaultAsync(p => p.Id == learningItemId);
    }
}