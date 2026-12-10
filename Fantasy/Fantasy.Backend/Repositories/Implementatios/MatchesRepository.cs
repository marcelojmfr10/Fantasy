using Fantasy.Backend.Data;
using Fantasy.Backend.Helpers;
using Fantasy.Backend.Repositories.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Responses;
using Microsoft.EntityFrameworkCore;

namespace Fantasy.Backend.Repositories.Implementatios;

public class MatchesRepository : GenericRepository<Match>, IMatchesRepository
{
    private readonly DataContext _context;

    public MatchesRepository(DataContext context) : base(context)
    {
        _context = context;
    }

    public async Task<ActionResponse<Match>> AddAsync(MatchDTO matchDTO)
    {
        var tournament = await _context.Tournaments.FindAsync(matchDTO.TournamentId);
        if (tournament == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR009"
            };
        }

        var local = await _context.Teams.FindAsync(matchDTO.LocalId);
        if (local == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR010"
            };
        }

        var visitor = await _context.Teams.FindAsync(matchDTO.VisitorId);
        if (visitor == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR011"
            };
        }

        var match = new Match
        {
            IsActive = matchDTO.IsActive,
            Date = matchDTO.Date,
            Tournament = tournament,
            Local = local,
            Visitor = visitor
        };

        _context.Add(match);
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Match>
            {
                WasSuccess = true,
                Result = match
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    public async Task<ActionResponse<int>> GetTotalRecordsAsync(PaginationDTO pagination)
    {
        var queryable = _context.Matches.AsQueryable();
        queryable = queryable.Where(x => x.TournamentId == pagination.Id);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Local.Name.Contains(pagination.Filter) ||
                                             x.Visitor.Name.Contains(pagination.Filter));
        }

        double count = await queryable.CountAsync();
        return new ActionResponse<int>
        {
            WasSuccess = true,
            Result = (int)count
        };
    }

    public override async Task<ActionResponse<IEnumerable<Match>>> GetAsync(PaginationDTO pagination)
    {
        var queryable = _context.Matches
            .AsNoTracking()
            .Include(x => x.Tournament)
            .Include(x => x.Local)
            .Include(x => x.Visitor)
            .AsQueryable();

        queryable = queryable.Where(x => x.TournamentId == pagination.Id);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Local.Name.Contains(pagination.Filter) ||
                                             x.Visitor.Name.Contains(pagination.Filter));
        }

        return new ActionResponse<IEnumerable<Match>>
        {
            WasSuccess = true,
            Result = await queryable
                .OrderBy(x => x.IsClosed)
                .ThenBy(x => x.Date)
                .Paginate(pagination)
                .ToListAsync()
        };
    }

    public override async Task<ActionResponse<Match>> GetAsync(int id)
    {
        var team = await _context.Matches
             .AsNoTracking()
             .Include(x => x.Tournament)
             .Include(x => x.Local)
             .Include(x => x.Visitor)
             .FirstOrDefaultAsync(c => c.Id == id);

        if (team == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR001"
            };
        }

        return new ActionResponse<Match>
        {
            WasSuccess = true,
            Result = team
        };
    }

    public async Task<ActionResponse<Match>> UpdateAsync(MatchDTO matchDTO)
    {
        var currentMatch = await _context.Matches.FindAsync(matchDTO.Id);
        if (currentMatch == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR012"
            };
        }

        var tournament = await _context.Tournaments.FindAsync(matchDTO.TournamentId);
        if (tournament == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR009"
            };
        }

        var local = await _context.Teams.FindAsync(matchDTO.LocalId);
        if (local == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR010"
            };
        }

        var visitor = await _context.Teams.FindAsync(matchDTO.VisitorId);
        if (visitor == null)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = "ERR011"
            };
        }

        currentMatch.Local = local;
        currentMatch.Visitor = visitor;
        currentMatch.GoalsVisitor = matchDTO.GoalsVisitor;
        currentMatch.GoalsLocal = matchDTO.GoalsLocal;
        currentMatch.Date = matchDTO.Date;
        currentMatch.IsActive = matchDTO.IsActive;

        var isFinished = currentMatch.GoalsLocal != null && currentMatch.GoalsVisitor != null;
        if (isFinished)
        {
            currentMatch.IsClosed = true;
        }

        try
        {
            // Partido y puntos en una sola transacción (compatible con EnableRetryOnFailure).
            await _context.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await _context.Database.BeginTransactionAsync();
                await _context.SaveChangesAsync(acceptAllChangesOnSuccess: false);
                if (isFinished)
                {
                    await UpdatePointsAsync(currentMatch);
                }
                await transaction.CommitAsync();
                _context.ChangeTracker.AcceptAllChanges();
            });

            return new ActionResponse<Match>
            {
                WasSuccess = true,
                Result = currentMatch
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Match>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    // 10 puntos por marcador exacto, 0 en cualquier otro caso. Un solo UPDATE.
    private Task<int> UpdatePointsAsync(Match match)
    {
        var goalsLocal = match.GoalsLocal;
        var goalsVisitor = match.GoalsVisitor;

        return _context.Predictions
            .Where(x => x.MatchId == match.Id)
            .ExecuteUpdateAsync(setters => setters.SetProperty(
                x => x.Points,
                x => x.GoalsLocal == goalsLocal && x.GoalsVisitor == goalsVisitor ? 10 : 0));
    }
}
