using Fantasy.Backend.Helpers;
using Fantasy.Backend.UnitsOfWork.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Fantasy.Backend.Controllers;

[ApiController]
[AdminWrites]
[Authorize(AuthenticationSchemes = JwtBearerDefaults.AuthenticationScheme)]
[Route("api/[controller]")]
public class MatchesController : GenericController<Match>
{
    private readonly IMatchesUnitOfWork _matchesUnitOfWork;

    private readonly IRealtimeNotifier _notifier;

    public MatchesController(IGenericUnitOfWork<Match> unitOfWork, IMatchesUnitOfWork matchesUnitOfWork,
        IRealtimeNotifier notifier) : base(unitOfWork)
    {
        _matchesUnitOfWork = matchesUnitOfWork;
        _notifier = notifier;
    }

    [HttpGet("paginated")]
    public override async Task<IActionResult> GetAsync(PaginationDTO pagination)
    {
        var response = await _matchesUnitOfWork.GetAsync(pagination);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return BadRequest();
    }

    [HttpGet("{id}")]
    public override async Task<IActionResult> GetAsync(int id)
    {
        var response = await _matchesUnitOfWork.GetAsync(id);
        if (response.WasSuccess)
        {
            return Ok(response.Result);
        }
        return NotFound(response.Message);
    }

    [HttpGet("totalRecordsPaginated")]
    public async Task<IActionResult> GetTotalRecordsAsync([FromQuery] PaginationDTO pagination)
    {
        var action = await _matchesUnitOfWork.GetTotalRecordsAsync(pagination);
        if (action.WasSuccess)
        {
            return Ok(action.Result);
        }
        return BadRequest();
    }

    [HttpPost("full")]
    public async Task<IActionResult> PostAsync(MatchDTO matchDTO)
    {
        var action = await _matchesUnitOfWork.AddAsync(matchDTO);
        if (action.WasSuccess)
        {
            await _notifier.MatchChangedAsync(matchDTO.TournamentId, action.Result!.Id);
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }

    [HttpPut("full")]
    public async Task<IActionResult> PutAsync(MatchDTO matchDTO)
    {
        var action = await _matchesUnitOfWork.UpdateAsync(matchDTO);
        if (action.WasSuccess)
        {
            await _notifier.MatchChangedAsync(matchDTO.TournamentId, matchDTO.Id);
            return Ok(action.Result);
        }
        return BadRequest(action.Message);
    }

    [HttpDelete("{id}")]
    public override async Task<IActionResult> DeleteAsync(int id)
    {
        // El torneo hay que leerlo antes de borrar el partido.
        var match = await _matchesUnitOfWork.GetAsync(id);
        var response = await base.DeleteAsync(id);
        if (response is NoContentResult && match.WasSuccess)
        {
            await _notifier.MatchChangedAsync(match.Result!.TournamentId, id);
        }
        return response;
    }
}
