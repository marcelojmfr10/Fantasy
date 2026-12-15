using Fantasy.Backend.Helpers;
using Fantasy.Backend.UnitsOfWork.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Enums;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fantasy.Backend.Controllers;

[ApiController]
[AdminWrites]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[Route("api/[controller]")]
public class UserGroupsController : GenericController<UserGroup>
{
    private readonly IUserGroupsUnitOfWork _userGroupsUnitOfWork;

    private readonly IGroupsUnitOfWork _groupsUnitOfWork;
    private readonly IRealtimeNotifier _notifier;

    public UserGroupsController(IGenericUnitOfWork<UserGroup> unitOfWork, IUserGroupsUnitOfWork userGroupsUnitOfWork,
        IGroupsUnitOfWork groupsUnitOfWork, IRealtimeNotifier notifier) : base(unitOfWork)
    {
        _userGroupsUnitOfWork = userGroupsUnitOfWork;
        _groupsUnitOfWork = groupsUnitOfWork;
        _notifier = notifier;
    }

    [HttpGet("paginated")]
    public override async Task<IActionResult> GetAsync(PaginationDTO pagination)
    {
        var response = await _userGroupsUnitOfWork.GetAsync(pagination);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return BadRequest();
    }

    [HttpGet("{id}")]
    public override async Task<IActionResult> GetAsync(int id)
    {
        var response = await _userGroupsUnitOfWork.GetAsync(id);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return NotFound(response.Message);
    }

    [OwnerWrite]
    [HttpPost("join")]
    public async Task<IActionResult> PostAsync(JoinGroupDTO joinGroupDTO)
    {
        joinGroupDTO.UserName = User.Identity!.Name!;
        var action = await _userGroupsUnitOfWork.JoinAsync(joinGroupDTO);
        if (action.WasSuccess)
        {
            await _notifier.MembersChangedAsync(action.Result!.Group.Id);
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }


    [HttpGet("totalRecordsPaginated")]
    public async Task<IActionResult> GetTotalRecordsAsync([FromQuery] PaginationDTO pagination)
    {
        var action = await _userGroupsUnitOfWork.GetTotalRecordsAsync(pagination);
        if (action.WasSuccess)
        {
            return Ok(action.Result);
        }
        return BadRequest();
    }

    [OwnerWrite]
    [HttpPost("full")]
    public async Task<IActionResult> PostAsync(UserGroupDTO userGroupDTO)
    {
        if (!User.IsInRole(nameof(UserType.Admin)) &&
            !await _groupsUnitOfWork.IsAdminAsync(userGroupDTO.GroupId, User.Identity!.Name!))
        {
            return Forbid(JwtBearerDefaults.AuthenticationScheme);
        }

        var action = await _userGroupsUnitOfWork.AddAsync(userGroupDTO);
        if (action.WasSuccess)
        {
            await _notifier.MembersChangedAsync(action.Result!.Group.Id);
            await _notifier.GroupsChangedAsync(action.Result.User.Email!);
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }

    [OwnerWrite]
    [HttpPut("full")]
    public async Task<IActionResult> PutAsync(UserGroupDTO userGroupDTO)
    {
        // El grupo se busca por la membresía: el GroupId del DTO no es de fiar.
        if (!User.IsInRole(nameof(UserType.Admin)) &&
            !await _userGroupsUnitOfWork.IsGroupAdminOfMemberAsync(userGroupDTO.Id, User.Identity!.Name!))
        {
            return Forbid(JwtBearerDefaults.AuthenticationScheme);
        }

        var action = await _userGroupsUnitOfWork.UpdateAsync(userGroupDTO);
        if (action.WasSuccess)
        {
            await _notifier.MembersChangedAsync(action.Result!.GroupId);
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }

    [HttpGet("{groupId}/{email}")]
    public async Task<IActionResult> GetAsync(int groupId, string email)
    {
        var response = await _userGroupsUnitOfWork.GetAsync(groupId, email);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return NotFound(response.Message);
    }

}
