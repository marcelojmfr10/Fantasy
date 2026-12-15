using Fantasy.Backend.Helpers;
using Fantasy.Backend.UnitsOfWork.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Enums;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fantasy.Backend.Controllers;

[ApiController]
[AdminWrites]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[Route("api/[controller]")]
public class GroupsController : GenericController<Group>
{
    private readonly IGroupsUnitOfWork _groupsUnitOfWork;

    public GroupsController(IGenericUnitOfWork<Group> unitOfWork, IGroupsUnitOfWork groupsUnitOfWork) : base(unitOfWork)
    {
        _groupsUnitOfWork = groupsUnitOfWork;
    }

    [AllowAnonymous]
    [HttpGet("all")]
    public async Task<IActionResult> GetAllAsync()
    {
        var response = await _groupsUnitOfWork.GetAllAsync();
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return BadRequest();
    }


    [HttpGet("paginated")]
    public override async Task<IActionResult> GetAsync(PaginationDTO pagination)
    {
        pagination.Email = User.Identity!.Name;
        var response = await _groupsUnitOfWork.GetAsync(pagination);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return BadRequest();
    }

    [AllowAnonymous]
    [HttpGet("{id}")]
    public override async Task<IActionResult> GetAsync(int id)
    {
        var response = await _groupsUnitOfWork.GetAsync(id);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return NotFound(response.Message);
    }

    [AllowAnonymous]
    [HttpGet("CheckPredictionsForAllMatches/{id}")]
    public async Task<IActionResult> CheckPredictionsForAllMatchesAsync(int id)
    {
        await _groupsUnitOfWork.CheckPredictionsForAllMatchesAsync(id);
        return Ok();
    }


    [HttpGet("code/{code}")]
    public async Task<IActionResult> GetAsync(string code)
    {
        var response = await _groupsUnitOfWork.GetAsync(code);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return NotFound(response.Message);
    }


    [HttpGet("totalRecordsPaginated")]
    public async Task<IActionResult> GetTotalRecordsAsync([FromQuery] PaginationDTO pagination)
    {
        pagination.Email = User.Identity!.Name;
        var action = await _groupsUnitOfWork.GetTotalRecordsAsync(pagination);
        if (action.WasSuccess)
        {
            return Ok(action.Result);
        }
        return BadRequest();
    }

    [OwnerWrite]
    [HttpPost("full")]
    public async Task<IActionResult> PostAsync(GroupDTO groupDTO)
    {
        groupDTO.AdminId = User.Identity!.Name!;
        var action = await _groupsUnitOfWork.AddAsync(groupDTO);
        if (action.WasSuccess)
        {
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }

    [OwnerWrite]
    [HttpPut("full")]
    public async Task<IActionResult> PutAsync(GroupDTO groupDTO)
    {
        if (!await CanManageAsync(groupDTO.Id))
        {
            return Forbid(JwtBearerDefaults.AuthenticationScheme);
        }

        var action = await _groupsUnitOfWork.UpdateAsync(groupDTO);
        if (action.WasSuccess)
        {
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }

    [OwnerWrite]
    [HttpDelete("{id}")]
    public override async Task<IActionResult> DeleteAsync(int id)
    {
        if (!await CanManageAsync(id))
        {
            return Forbid(JwtBearerDefaults.AuthenticationScheme);
        }
        return await base.DeleteAsync(id);
    }

    private async Task<bool> CanManageAsync(int groupId) => User.IsInRole(nameof(UserType.Admin)) ||
        await _groupsUnitOfWork.IsAdminAsync(groupId, User.Identity!.Name!);
}
