using Fantasy.Backend.Data;
using Fantasy.Backend.Helpers;
using Fantasy.Backend.Repositories.Interfaces;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Responses;
using Microsoft.EntityFrameworkCore;

namespace Fantasy.Backend.Repositories.Implementatios;

public class GroupsRepository : GenericRepository<Group>, IGroupsRepository
{
    private readonly DataContext _context;
    private readonly IFileStorage _fileStorage;
    private readonly IUsersRepository _usersRepository;

    public GroupsRepository(DataContext context, IFileStorage fileStorage, IUsersRepository usersRepository) : base(context)
    {
        _context = context;
        _fileStorage = fileStorage;
        _usersRepository = usersRepository;
    }

    public override async Task<ActionResponse<IEnumerable<Group>>> GetAsync(PaginationDTO pagination)
    {
        var queryable = _context.Groups.Where(x => x.Members!.Any(x => x.User.Email == pagination.Email));

        if (!string.IsNullOrWhiteSpace(pagination.Filter))
        {
            queryable = queryable.Where(x => x.Name.Contains(pagination.Filter));
        }

        return new ActionResponse<IEnumerable<Group>>
        {
            WasSuccess = true,
            Result = await SelectGroup(queryable.OrderBy(x => x.Name).Paginate(pagination)).ToListAsync()
        };
    }

    public override async Task<ActionResponse<Group>> GetAsync(int id)
    {
        var group = await SelectGroup(_context.Groups.Where(x => x.Id == id)).FirstOrDefaultAsync();

        if (group == null)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR001"
            };
        }

        return new ActionResponse<Group>
        {
            WasSuccess = true,
            Result = group
        };
    }

    // De los miembros solo se trae el Id: la UI únicamente usa MembersCount.
    private static IQueryable<Group> SelectGroup(IQueryable<Group> queryable) => queryable
        .Select(x => new Group
        {
            Id = x.Id,
            Name = x.Name,
            AdminId = x.AdminId,
            Admin = x.Admin,
            TournamentId = x.TournamentId,
            Tournament = x.Tournament,
            Code = x.Code,
            Image = x.Image,
            IsActive = x.IsActive,
            Remarks = x.Remarks,
            Members = x.Members!.Select(m => new UserGroup { Id = m.Id }).ToList()
        })
        .AsNoTracking()
        .AsSplitQuery();

    public async Task<ActionResponse<Group>> AddAsync(GroupDTO groupDTO)
    {
        var admin = await _usersRepository.GetUserAsync(groupDTO.AdminId);
        if (admin == null)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR013"
            };
        }

        var tournament = await _context.Tournaments.FindAsync(groupDTO.TournamentId);
        if (tournament == null)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR009"
            };
        }

        var code = string.Empty;
        var exists = true;
        do
        {
            code = Guid.NewGuid().ToString().Substring(0, 6).ToUpper();
            exists = await _context.Groups.AnyAsync(x => x.Code == code);
        } while (exists);

        var group = new Group
        {
            Admin = admin,
            Tournament = tournament,
            Code = code,
            IsActive = true,
            Name = groupDTO.Name,
            Remarks = groupDTO.Remarks,
            Members = [
                new UserGroup { User = admin, IsActive = true },
            ]
        };

        if (!string.IsNullOrEmpty(groupDTO.Image))
        {
            var imageBase64 = Convert.FromBase64String(groupDTO.Image!);
            group.Image = await _fileStorage.SaveFileAsync(imageBase64, ".jpg", "groups");
        }

        _context.Add(group);
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Group>
            {
                WasSuccess = true,
                Result = group
            };
        }
        catch (DbUpdateException)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR003"
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    public async Task<ActionResponse<int>> GetTotalRecordsAsync(PaginationDTO pagination)
    {
        var queryable = _context.Groups.AsQueryable();
        queryable = queryable.Where(x => x.Members!.Any(x => x.User.Email == pagination.Email));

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

    public async Task<ActionResponse<Group>> UpdateAsync(GroupDTO groupDTO)
    {
        var currentGroup = await _context.Groups.FindAsync(groupDTO.Id);
        if (currentGroup == null)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR014"
            };
        }

        if (!string.IsNullOrEmpty(groupDTO.Image))
        {
            var imageBase64 = Convert.FromBase64String(groupDTO.Image!);
            currentGroup.Image = await _fileStorage.SaveFileAsync(imageBase64, ".jpg", "groups");
        }

        currentGroup.Name = groupDTO.Name;
        currentGroup.IsActive = groupDTO.IsActive;
        currentGroup.Remarks = groupDTO.Remarks;

        _context.Update(currentGroup);
        try
        {
            await _context.SaveChangesAsync();
            return new ActionResponse<Group>
            {
                WasSuccess = true,
                Result = currentGroup
            };
        }
        catch (DbUpdateException)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR003"
            };
        }
        catch (Exception exception)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = exception.Message
            };
        }
    }

    public async Task<ActionResponse<Group>> GetAsync(string code)
    {
        var group = await _context.Groups.AsNoTracking().FirstOrDefaultAsync(x => x.Code == code);

        if (group == null)
        {
            return new ActionResponse<Group>
            {
                WasSuccess = false,
                Message = "ERR001"
            };
        }

        return new ActionResponse<Group>
        {
            WasSuccess = true,
            Result = group
        };
    }

    public async Task CheckPredictionsForAllMatchesAsync(int id)
    {
        var currentGroup = await _context.Groups
            .Where(x => x.Id == id)
            .Select(x => new { x.TournamentId })
            .FirstOrDefaultAsync();

        if (currentGroup == null)
        {
            return;
        }

        var userIds = await _context.UserGroups
            .Where(x => x.GroupId == id)
            .Select(x => x.UserId)
            .ToListAsync();

        var matchIds = await _context.Matches
            .Where(x => x.TournamentId == currentGroup.TournamentId)
            .Select(x => x.Id)
            .ToListAsync();

        // Una sola consulta con lo existente, en lugar de una por miembro y partido.
        var existing = (await _context.Predictions
                .Where(x => x.GroupId == id)
                .Select(x => new { x.UserId, x.MatchId })
                .ToListAsync())
            .Select(x => (x.UserId, x.MatchId))
            .ToHashSet();

        var newPredictions = (from userId in userIds
                              from matchId in matchIds
                              where !existing.Contains((userId, matchId))
                              select new Prediction
                              {
                                  GroupId = id,
                                  MatchId = matchId,
                                  TournamentId = currentGroup.TournamentId,
                                  UserId = userId
                              }).ToList();

        if (newPredictions.Count == 0)
        {
            return;
        }

        _context.AddRange(newPredictions);
        try
        {
            await _context.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Otra petición simultánea ya las creó (índice único).
        }
    }

    public async Task<ActionResponse<IEnumerable<Group>>> GetAllAsync()
    {
        var groups = await _context.Groups
            .AsNoTracking()
            .Include(x => x.Admin)
            .Include(x => x.Tournament)
            .Where(x => x.IsActive)
            .OrderBy(x => x.Name)
            .ToListAsync();

        return new ActionResponse<IEnumerable<Group>>
        {
            WasSuccess = true,
            Result = groups
        };
    }

    public Task<bool> IsAdminAsync(int groupId, string email) =>
        _context.Groups.AnyAsync(x => x.Id == groupId && x.Admin.Email == email);
}
