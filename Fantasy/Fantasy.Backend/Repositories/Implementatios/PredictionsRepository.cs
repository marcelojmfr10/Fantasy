using Fantasy.Backend.Data;
using Fantasy.Backend.Helpers;
using Fantasy.Backend.Repositories.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Responses;
using Microsoft.EntityFrameworkCore;

namespace Fantasy.Backend.Repositories.Implementatios;

public class PredictionsRepository : GenericRepository<Prediction>, IPredictionsRepository
{
    private readonly DataContext _context;
    private readonly IUsersRepository _usersRepository;

    public PredictionsRepository(DataContext context, IUsersRepository usersRepository) : base(context)
    {
        _context = context;
        _usersRepository = usersRepository;
    }

    public override async Task<ActionResponse<IEnumerable<Prediction>>> GetAsync(PaginationDTO pagination)
    {
        var queryable = _context.Predictions
            .AsNoTracking()
            .Include(x => x.Match)
            .ThenInclude(x => x.Local)
            .Include(x => x.Match)
            .ThenInclude(x => x.Visitor)
            .AsQueryable();

        queryable = queryable.Where(x => x.GroupId == pagination.Id);
        queryable = queryable.Where(x => x.User.Email == pagination.Email);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Match.Local.Name.Contains(pagination.Filter) ||
                                             x.Match.Visitor.Name.Contains(pagination.Filter));
        }

        return new ActionResponse<IEnumerable<Prediction>>
        {
            WasSuccess = true,
            Result = await queryable
                .OrderBy(x => x.Match.IsClosed)
                .ThenBy(x => x.Match.Date)
                .Paginate(pagination)
                .ToListAsync()
        };
    }

    public async Task<ActionResponse<Prediction>> GetAsync(int id, string email)
    {
        // Solo el dueño: un pronóstico ajeno se trata como inexistente.
        var prediction = await _context.Predictions
            .AsNoTracking()
            .Include(x => x.Match)
            .ThenInclude(x => x.Local)
            .Include(x => x.Match)
            .ThenInclude(x => x.Visitor)
            .FirstOrDefaultAsync(x => x.Id == id && x.User.Email == email);

        if (prediction == null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR001"
            };
        }

        return new ActionResponse<Prediction>
        {
            WasSuccess = true,
            Result = prediction
        };
    }

    public async Task<ActionResponse<Prediction>> AddAsync(PredictionDTO predictionDTO)
    {
        var user = await _usersRepository.GetUserAsync(Guid.Parse(predictionDTO.UserId));
        if (user == null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR013"
            };
        }

        var group = await _context.Groups.FindAsync(predictionDTO.GroupId);
        if (group == null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR014"
            };
        }

        var tournament = await _context.Tournaments.FindAsync(predictionDTO.TournamentId);
        if (tournament == null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR009"
            };
        }

        var match = await _context.Matches.FindAsync(predictionDTO.MatchId);
        if (match == null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR012"
            };
        }

        var prediction = new Prediction
        {
            GoalsLocal = predictionDTO.GoalsLocal,
            GoalsVisitor = predictionDTO.GoalsVisitor,
            Group = group,
            Tournament = tournament,
            Match = match,
            User = user,
        };

        _context.Add(prediction);
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Prediction>
            {
                WasSuccess = true,
                Result = prediction
            };
        }
        catch (DbUpdateException)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR003"
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    public async Task<ActionResponse<int>> GetTotalRecordsAsync(PaginationDTO pagination)
    {
        var queryable = _context.Predictions.AsQueryable();
        queryable = queryable.Where(x => x.GroupId == pagination.Id);
        queryable = queryable.Where(x => x.User.Email == pagination.Email);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Match.Local.Name.Contains(pagination.Filter) ||
                                             x.Match.Visitor.Name.Contains(pagination.Filter));
        }

        double count = await queryable.CountAsync();
        return new ActionResponse<int>
        {
            WasSuccess = true,
            Result = (int)count
        };
    }

    public async Task<ActionResponse<Prediction>> UpdateAsync(PredictionDTO predictionDTO, string email)
    {
        // Solo el dueño puede editar: un pronóstico ajeno se trata como inexistente.
        var currentPrediction = await _context.Predictions
            .Include(x => x.Match)
            .FirstOrDefaultAsync(x => x.Id == predictionDTO.Id && x.User.Email == email);

        if (currentPrediction == null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR016"
            };
        }

        if (currentPrediction.Match.GoalsLocal != null || currentPrediction.Match.GoalsVisitor != null)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR018"
            };
        }

        var difference = currentPrediction.Match.Date - DateTime.UtcNow;
        var minutes = difference.TotalMinutes;
        if (minutes <= 10)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR018"
            };
        }

        var isActiveMember = await _context.UserGroups.AnyAsync(x =>
            x.GroupId == currentPrediction.GroupId && x.UserId == currentPrediction.UserId && x.IsActive);
        if (!isActiveMember)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR019"
            };
        }

        currentPrediction.GoalsLocal = predictionDTO.GoalsLocal;
        currentPrediction.GoalsVisitor = predictionDTO.GoalsVisitor;
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Prediction>
            {
                WasSuccess = true,
                Result = currentPrediction
            };
        }
        catch (DbUpdateException)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = "ERR003"
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Prediction>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    public async Task<ActionResponse<IEnumerable<PositionDTO>>> GetPositionsAsync(PaginationDTO pagination)
    {
        // Se agrupa por UserId (no por la entidad completa) y solo se traen las columnas que se muestran.
        var totals = PositionsQuery(pagination)
            .GroupBy(x => x.UserId)
            .Select(g => new { UserId = g.Key, Points = g.Sum(x => x.Points ?? 0) });

        var rows = await totals
            .Join(_context.Users, t => t.UserId, u => u.Id,
                (t, u) => new { u.Id, u.FirstName, u.LastName, u.Email, u.Photo, t.Points })
            .OrderByDescending(x => x.Points)
            .ThenBy(x => x.FirstName)
            .ThenBy(x => x.LastName)
            .ThenBy(x => x.Id)
            .Paginate(pagination)
            .ToListAsync();

        return new ActionResponse<IEnumerable<PositionDTO>>
        {
            WasSuccess = true,
            Result = rows.Select(x => new PositionDTO
            {
                User = new User { Id = x.Id, FirstName = x.FirstName, LastName = x.LastName, Email = x.Email, Photo = x.Photo },
                Points = x.Points
            }).ToList()
        };
    }

    public async Task<ActionResponse<int>> GetTotalRecordsForPositionsAsync(PaginationDTO pagination)
    {
        return new ActionResponse<int>
        {
            WasSuccess = true,
            Result = await PositionsQuery(pagination).Select(x => x.UserId).Distinct().CountAsync()
        };
    }

    private IQueryable<Prediction> PositionsQuery(PaginationDTO pagination)
    {
        var queryable = _context.Predictions.Where(x => x.GroupId == pagination.Id && x.Points.HasValue);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.User.FirstName.Contains(pagination.Filter) ||
                                             x.User.LastName.Contains(pagination.Filter));
        }

        return queryable;
    }

    public async Task<ActionResponse<IEnumerable<Prediction>>> GetAllPredictionsAsync(PaginationDTO pagination, bool isAdmin)
    {
        var queryable = MatchPredictionsQuery(pagination, isAdmin)
            .AsNoTracking()
            .Include(x => x.Match)
            .ThenInclude(x => x.Local)
            .Include(x => x.Match)
            .ThenInclude(x => x.Visitor)
            .Include(x => x.User);

        return new ActionResponse<IEnumerable<Prediction>>
        {
            WasSuccess = true,
            Result = await queryable
                .OrderBy(x => x.User.FirstName)
                .ThenBy(x => x.User.LastName)
                .Paginate(pagination)
                .ToListAsync()
        };
    }

    public async Task<ActionResponse<int>> GetTotalRecordsAllPredictionsAsync(PaginationDTO pagination, bool isAdmin)
    {
        return new ActionResponse<int>
        {
            WasSuccess = true,
            Result = await MatchPredictionsQuery(pagination, isAdmin).CountAsync()
        };
    }

    // Los pronósticos ajenos solo se ven dentro del grupo y cuando el partido ya no admite cambios (ver UpdateAsync).
    private IQueryable<Prediction> MatchPredictionsQuery(PaginationDTO pagination, bool isAdmin)
    {
        var lockedUntil = DateTime.UtcNow.AddMinutes(10);
        var queryable = _context.Predictions
            .Where(x => x.GroupId == pagination.Id && x.MatchId == pagination.Id2)
            .Where(x => x.User.Email == pagination.Email ||
                        x.Match.GoalsLocal != null || x.Match.GoalsVisitor != null || x.Match.Date <= lockedUntil);

        if (!isAdmin)
        {
            queryable = queryable.Where(x => _context.UserGroups.Any(m =>
                m.GroupId == x.GroupId && m.User.Email == pagination.Email));
        }

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.User.FirstName.Contains(pagination.Filter) ||
                                             x.User.LastName.Contains(pagination.Filter));
        }

        return queryable;
    }

    public async Task<ActionResponse<IEnumerable<Prediction>>> GetBalanceAsync(PaginationDTO pagination)
    {
        var queryable = _context.Predictions
            .AsNoTracking()
            .Include(x => x.Match)
            .ThenInclude(x => x.Local)
            .Include(x => x.Match)
            .ThenInclude(x => x.Visitor)
            .Include(x => x.User)
            .AsQueryable();

        queryable = queryable.Where(x => x.Match.GoalsLocal != null && x.Match.GoalsVisitor != null);
        queryable = queryable.Where(x => x.GroupId == pagination.Id);
        queryable = queryable.Where(x => x.User.Email == pagination.Email);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Match.Local.Name.Contains(pagination.Filter) ||
                                                x.Match.Visitor.Name.Contains(pagination.Filter));
        }

        return new ActionResponse<IEnumerable<Prediction>>
        {
            WasSuccess = true,
            Result = await queryable
                .OrderBy(x => x.Match.Date)
                .ThenBy(x => x.Id)
                .Paginate(pagination)
                .ToListAsync()
        };
    }

    public async Task<ActionResponse<int>> GetTotalRecordsBalanceAsync(PaginationDTO pagination)
    {
        var queryable = _context.Predictions.AsQueryable();
        queryable = queryable.Where(x => x.Match.GoalsLocal != null && x.Match.GoalsVisitor != null);
        queryable = queryable.Where(x => x.GroupId == pagination.Id);
        queryable = queryable.Where(x => x.User.Email == pagination.Email);

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Match.Local.Name.Contains(pagination.Filter) ||
                                             x.Match.Visitor.Name.Contains(pagination.Filter));
        }

        double count = await queryable.CountAsync();
        return new ActionResponse<int>
        {
            WasSuccess = true,
            Result = (int)count
        };
    }

    public virtual bool CanWatch(Prediction prediction)
    {
        if (prediction.Match.GoalsLocal != null || prediction.Match.GoalsVisitor != null)
        {
            return true;
        }

        var dateMatch = prediction.Match.Date.ToLocalTime();
        var currentDate = DateTime.Now;
        var minutesMatch = dateMatch.Subtract(DateTime.MinValue).TotalMinutes;
        var minutesNow = currentDate.Subtract(DateTime.MinValue).TotalMinutes;
        var difference = minutesNow - minutesMatch;
        var canWatch = difference >= -10;
        return canWatch;
    }
}
