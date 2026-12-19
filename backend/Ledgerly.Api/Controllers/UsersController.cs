using Ledgerly.Api.Contracts;
using Ledgerly.Api.Domain;
using Ledgerly.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
namespace Ledgerly.Api.Controllers;

[ApiController, Route("api/users"), Authorize(Roles = UserRoles.SystemAdmin)]
public class UsersController(UsersService users) : ControllerBase
{
    [HttpGet] public Task<List<UserDto>> List() => users.List();
    [HttpPost] public async Task<ActionResult<UserDto>> Create(CreateUserRequest r)
    {
        var user = await users.CreateAdmin(r);
        return Created($"/api/users/{user.Id}", user);
    }
}
