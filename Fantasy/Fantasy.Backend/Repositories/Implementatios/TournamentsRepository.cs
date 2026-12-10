using Fantasy.Backend.Data;
using Fantasy.Backend.Helpers;
using Fantasy.Backend.Repositories.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Responses;
using Microsoft.EntityFrameworkCore;

namespace Fantasy.Backend.Repositories.Implementatios;

public class TournamentsRepository : GenericRepository<Tournament>, ITournamentsRepository
{
    private readonly DataContext _context;
    private readonly IFileStorage _fileStorage;

    public TournamentsRepository(DataContext context, IFileStorage fileStorage) : base(context)
    {
        _context = context;
        _fileStorage = fileStorage;
    }

    public async Task<ActionResponse<Tournament>> AddAsync(TournamentDTO tournamentDTO)
    {
        var tournament = new Tournament
        {
            IsActive = tournamentDTO.IsActive,
            Name = tournamentDTO.Name,
            Remarks = tournamentDTO.Remarks,
            TournamentTeams = []
        };

        if (!string.IsNullOrEmpty(tournamentDTO.Image))
        {
            var imageBase64 = Convert.FromBase64String(tournamentDTO.Image!);
            tournament.Image = await _fileStorage.SaveFileAsync(imageBase64, ".jpg", "tournaments");
        }

        _context.Add(tournament);
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Tournament>
            {
                WasSuccess = true,
                Result = tournament
            };
        }
        catch (DbUpdateException)
        {
            return new ActionResponse<Tournament>
            {
                WasSuccess = false,
                Message = "ERR003"
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Tournament>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    public async Task<IEnumerable<Tournament>> GetComboAsync()
    {
        return await _context.Tournaments
            .AsNoTracking()
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .ToListAsync();
    }

    public override async Task<ActionResponse<IEnumerable<Tournament>>> GetAsync(PaginationDTO pagination)
    {
        var queryable = _context.Tournaments.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Name.Contains(pagination.Filter));
        }

        return new ActionResponse<IEnumerable<Tournament>>
        {
            WasSuccess = true,
            Result = await queryable
                .OrderBy(x => x.Name)
                .Paginate(pagination)
                .Select(x => new Tournament
                {
                    Id = x.Id,
                    Name = x.Name,
                    Image = x.Image,
                    IsActive = x.IsActive,
                    Remarks = x.Remarks,
                    // Solo Ids: se usan para MatchesCount y TeamsCount.
                    Matches = x.Matches!.Select(m => new Match { Id = m.Id }).ToList(),
                    TournamentTeams = x.TournamentTeams!.Select(t => new TournamentTeam { Id = t.Id }).ToList()
                })
                .AsSplitQuery()
                .ToListAsync()
        };
    }

    public override async Task<ActionResponse<Tournament>> GetAsync(int id)
    {
        var tournament = await _context.Tournaments
             .AsNoTracking()
             .Include(x => x.TournamentTeams!)
             .ThenInclude(x => x.Team)
             .FirstOrDefaultAsync(c => c.Id == id);

        if (tournament == null)
        {
            return new ActionResponse<Tournament>
            {
                WasSuccess = false,
                Message = "ERR001"
            };
        }

        return new ActionResponse<Tournament>
        {
            WasSuccess = true,
            Result = tournament
        };
    }

    public async Task<ActionResponse<int>> GetTotalRecordsAsync(PaginationDTO pagination)
    {
        var queryable = _context.Tournaments.AsQueryable();

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Name.Contains(pagination.Filter));
        }

        double count = await queryable.CountAsync();
        return new ActionResponse<int>
        {
            WasSuccess = true,
            Result = (int)count
        };
    }

    public async Task<ActionResponse<Tournament>> UpdateAsync(TournamentDTO tournamentDTO)
    {
        var currentTeam = await _context.Tournaments.FindAsync(tournamentDTO.Id);
        if (currentTeam == null)
        {
            return new ActionResponse<Tournament>
            {
                WasSuccess = false,
                Message = "ERR009"
            };
        }

        if (!string.IsNullOrEmpty(tournamentDTO.Image))
        {
            var imageBase64 = Convert.FromBase64String(tournamentDTO.Image!);
            currentTeam.Image = await _fileStorage.SaveFileAsync(imageBase64, ".jpg", "tournaments");
        }

        currentTeam.Name = tournamentDTO.Name;
        currentTeam.IsActive = tournamentDTO.IsActive;
        currentTeam.Remarks = tournamentDTO.Remarks;

        _context.Update(currentTeam);
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Tournament>
            {
                WasSuccess = true,
                Result = currentTeam
            };
        }
        catch (DbUpdateException)
        {
            return new ActionResponse<Tournament>
            {
                WasSuccess = false,
                Message = "ERR003"
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Tournament>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }
}
