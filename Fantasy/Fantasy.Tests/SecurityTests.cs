using Fantasy.Backend.Data;
using Fantasy.Backend.Helpers;
using Fantasy.Shared.DTOs;
using Fantasy.Shared.Entities;
using Fantasy.Shared.Enums;
using Fantasy.Shared.Realtime;
using Fantasy.Shared.Responses;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Fantasy.Tests;

/// <summary>
/// Pruebas HTTP de permisos. Usan una base temporal en LocalDB que se crea y borra aquí.
/// </summary>
[TestClass]
[DoNotParallelize]
public class SecurityTests
{
    private const string Database = "FantasyTests_Security";
    private const string Password = "Prueba123!";

    private static WebApplicationFactory<Program> _factory = null!;
    private static int _countryId;

    [ClassInitialize]
    public static async Task InitializeAsync(TestContext _)
    {
        // Las variables de entorno mandan sobre appsettings.json.
        Environment.SetEnvironmentVariable("ConnectionStrings__DatabaseConnection",
            $"Server=(localdb)\\MSSQLLocalDB;Database={Database};Integrated Security=true;TrustServerCertificate=true");
        Environment.SetEnvironmentVariable("ConnectionStrings__AzureStorage", "UseDevelopmentStorage=true");
        Environment.SetEnvironmentVariable("jwtKey", "clave-solo-para-pruebas-0123456789-0123456789-0123456789");

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services => services.AddScoped<IMailHelper, NoMailHelper>()));

        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DataContext>();
        if (context.Database.GetDbConnection().Database != Database)
        {
            throw new InvalidOperationException("Las pruebas no apuntan a la base temporal.");
        }

        await context.Database.EnsureDeletedAsync();
        await context.Database.EnsureCreatedAsync();

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        await roles.CreateAsync(new IdentityRole(UserType.Admin.ToString()));
        await roles.CreateAsync(new IdentityRole(UserType.User.ToString()));

        var country = new Country { Name = "Guatemala" };
        context.Countries.Add(country);
        await context.SaveChangesAsync();
        _countryId = country.Id;
    }

    [ClassCleanup]
    public static async Task CleanupAsync()
    {
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<DataContext>();
            if (context.Database.GetDbConnection().Database == Database)
            {
                await context.Database.EnsureDeletedAsync();
            }
        }
        await _factory.DisposeAsync();
    }

    // ---------- 1. Registro ----------

    [TestMethod]
    public async Task Anonymous_registration_asking_for_admin_creates_a_normal_user()
    {
        await AssertRegistrationResultAsync(CreateClient(), UserType.Admin, UserType.User);
    }

    [TestMethod]
    public async Task Registration_without_user_type_creates_a_normal_user()
    {
        await AssertRegistrationResultAsync(CreateClient(), null, UserType.User);
    }

    [TestMethod]
    public async Task Normal_user_cannot_register_an_admin()
    {
        var (client, _) = await LoginAsNewUserAsync(UserType.User);
        await AssertRegistrationResultAsync(client, UserType.Admin, UserType.User);
    }

    [TestMethod]
    public async Task Admin_can_register_an_admin()
    {
        var (client, _) = await LoginAsNewUserAsync(UserType.Admin);
        await AssertRegistrationResultAsync(client, UserType.Admin, UserType.Admin);
    }

    // ---------- 2. Administración solo para administradores ----------

    [TestMethod]
    [DataRow("PUT", "api/matches/full")]
    [DataRow("POST", "api/matches/full")]
    [DataRow("PUT", "api/matches")]
    [DataRow("POST", "api/matches")]
    [DataRow("DELETE", "api/matches/1")]
    [DataRow("POST", "api/tournaments/full")]
    [DataRow("DELETE", "api/tournaments/1")]
    [DataRow("POST", "api/tournamentTeams/full")]
    [DataRow("DELETE", "api/tournamentTeams/1")]
    [DataRow("POST", "api/teams/full")]
    [DataRow("DELETE", "api/teams/1")]
    [DataRow("POST", "api/countries")]
    [DataRow("DELETE", "api/countries/999999")]
    public async Task Normal_user_cannot_write_admin_data(string method, string url)
    {
        var (client, _) = await LoginAsNewUserAsync(UserType.User);

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = JsonContent.Create(new { })
        });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task Normal_user_can_still_read_matches()
    {
        var data = await CreateMatchWithPredictionAsync();

        var response = await data.OwnerClient.GetAsync($"api/matches/{data.MatchId}");

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task Admin_can_close_a_match_and_points_are_assigned()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (admin, _) = await LoginAsNewUserAsync(UserType.Admin);

        var response = await admin.PutAsJsonAsync("api/matches/full", new MatchDTO
        {
            Id = data.MatchId,
            TournamentId = data.TournamentId,
            LocalId = data.LocalId,
            VisitorId = data.VisitorId,
            Date = DateTime.UtcNow.AddDays(1),
            IsActive = true,
            GoalsLocal = 1,
            GoalsVisitor = 0
        });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(10, (await FindPredictionAsync(data.PredictionId)).Points);
    }

    // ---------- 3. Pronósticos solo del dueño ----------

    [TestMethod]
    public async Task Owner_can_edit_own_prediction()
    {
        var data = await CreateMatchWithPredictionAsync();

        var response = await data.OwnerClient.PutAsJsonAsync("api/predictions/full", data.Edit(3, 2));

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(3, (await FindPredictionAsync(data.PredictionId)).GoalsLocal);
    }

    [TestMethod]
    public async Task User_cannot_edit_another_users_prediction()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (intruder, intruderId) = await LoginAsNewUserAsync(UserType.User);
        var edit = data.Edit(9, 9);
        edit.UserId = intruderId;

        var response = await intruder.PutAsJsonAsync("api/predictions/full", edit);

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(1, (await FindPredictionAsync(data.PredictionId)).GoalsLocal);
    }

    [TestMethod]
    [DataRow("PUT", "api/predictions")]
    [DataRow("POST", "api/predictions")]
    [DataRow("POST", "api/predictions/full")]
    [DataRow("DELETE", "api/predictions/1")]
    public async Task Normal_user_cannot_use_other_prediction_writes(string method, string url)
    {
        var (client, _) = await LoginAsNewUserAsync(UserType.User);

        var response = await client.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = JsonContent.Create(new { })
        });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    // ---------- 4. Tiempo real ----------

    [TestMethod]
    public async Task Realtime_hub_is_available()
    {
        var response = await CreateClient().PostAsync("hubs/fantasy/negotiate?negotiateVersion=1", null);

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode);
    }

    [TestMethod]
    public async Task Activating_a_member_notifies_the_group()
    {
        var data = await CreateMatchWithPredictionAsync();
        await using var connection = await ConnectHubAsync(data.OwnerClient);
        var received = new TaskCompletionSource<int>();
        connection.On<int>(HubEvents.MembersChanged, groupId => received.TrySetResult(groupId));
        await connection.InvokeAsync(HubEvents.SubscribeGroup, data.GroupId);

        var response = await data.OwnerClient.PutAsJsonAsync("api/userGroups/full",
            new UserGroupDTO { Id = data.UserGroupId, GroupId = data.GroupId, UserId = data.OwnerId, IsActive = true });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(data.GroupId, await received.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    [TestMethod]
    public async Task Changing_country_returns_a_token_with_the_new_country()
    {
        var (client, _) = await LoginAsNewUserAsync(UserType.User);
        int countryId;
        using (var scope = _factory.Services.CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<DataContext>();
            var country = new Country { Name = $"País {Guid.NewGuid():N}" };
            context.Countries.Add(country);
            await context.SaveChangesAsync();
            countryId = country.Id;
        }

        var response = await client.PutAsJsonAsync("api/accounts",
            new { FirstName = "Ana", LastName = "User", CountryId = countryId, Country = new { Id = countryId, Name = "País" } });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        var token = await response.Content.ReadFromJsonAsync<TokenDTO>();
        var claims = new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().ReadJwtToken(token!.Token).Claims.ToList();
        Assert.AreEqual(countryId.ToString(), claims.Single(x => x.Type == "CountryId").Value);
        Assert.AreEqual("Ana", claims.Single(x => x.Type == "FirstName").Value);
    }

    [TestMethod]
    public async Task Adding_a_member_notifies_that_user()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (added, addedId) = await LoginAsNewUserAsync(UserType.User);
        await using var connection = await ConnectHubAsync(added);
        var received = new TaskCompletionSource();
        connection.On(HubEvents.GroupsChanged, () => received.TrySetResult());

        var response = await data.OwnerClient.PostAsJsonAsync("api/userGroups/full",
            new UserGroupDTO { GroupId = data.GroupId, UserId = addedId });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        await received.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    [TestMethod]
    public async Task Closing_a_match_notifies_the_tournament()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (admin, _) = await LoginAsNewUserAsync(UserType.Admin);
        await using var connection = await ConnectHubAsync(data.OwnerClient);
        var received = new TaskCompletionSource<int>();
        connection.On<int, int>(HubEvents.MatchChanged, (_, matchId) => received.TrySetResult(matchId));
        await connection.InvokeAsync(HubEvents.SubscribeGroup, data.GroupId);

        var response = await admin.PutAsJsonAsync("api/matches/full", new MatchDTO
        {
            Id = data.MatchId,
            TournamentId = data.TournamentId,
            LocalId = data.LocalId,
            VisitorId = data.VisitorId,
            Date = DateTime.UtcNow.AddDays(1),
            IsActive = true,
            GoalsLocal = 1,
            GoalsVisitor = 0
        });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
        Assert.AreEqual(data.MatchId, await received.Task.WaitAsync(TimeSpan.FromSeconds(10)));
    }

    // ---------- 5. Grupos: solo su administrador ----------

    [TestMethod]
    public async Task Member_cannot_activate_himself()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (intruder, intruderId) = await LoginAsNewUserAsync(UserType.User);
        var memberId = await AddMemberAsync(data.GroupId, intruderId);

        var response = await intruder.PutAsJsonAsync("api/userGroups/full",
            new UserGroupDTO { Id = memberId, GroupId = data.GroupId, UserId = intruderId, IsActive = true });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.IsFalse((await FindMemberAsync(memberId)).IsActive);
    }

    [TestMethod]
    public async Task User_cannot_add_members_to_another_users_group()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (intruder, intruderId) = await LoginAsNewUserAsync(UserType.User);

        var response = await intruder.PostAsJsonAsync("api/userGroups/full",
            new UserGroupDTO { GroupId = data.GroupId, UserId = intruderId });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [TestMethod]
    public async Task Group_admin_and_admin_can_manage_members()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (admin, _) = await LoginAsNewUserAsync(UserType.Admin);
        var (_, newUserId) = await LoginAsNewUserAsync(UserType.User);

        var added = await data.OwnerClient.PostAsJsonAsync("api/userGroups/full",
            new UserGroupDTO { GroupId = data.GroupId, UserId = newUserId });
        var updated = await admin.PutAsJsonAsync("api/userGroups/full",
            new UserGroupDTO { Id = data.UserGroupId, GroupId = data.GroupId, UserId = data.OwnerId, IsActive = true });

        Assert.AreEqual(HttpStatusCode.OK, added.StatusCode, await added.Content.ReadAsStringAsync());
        Assert.AreEqual(HttpStatusCode.OK, updated.StatusCode, await updated.Content.ReadAsStringAsync());
    }

    [TestMethod]
    [DataRow("PUT", "api/userGroups")]
    [DataRow("POST", "api/userGroups")]
    [DataRow("DELETE", "api/userGroups/{member}")]
    [DataRow("PUT", "api/groups")]
    [DataRow("POST", "api/groups")]
    [DataRow("DELETE", "api/groups/{group}")]
    [DataRow("PUT", "api/groups/full")]
    public async Task User_cannot_write_another_users_group(string method, string url)
    {
        var data = await CreateMatchWithPredictionAsync();
        var (intruder, _) = await LoginAsNewUserAsync(UserType.User);
        url = url.Replace("{group}", data.GroupId.ToString()).Replace("{member}", data.UserGroupId.ToString());

        var response = await intruder.SendAsync(new HttpRequestMessage(new HttpMethod(method), url)
        {
            Content = JsonContent.Create(new GroupDTO { Id = data.GroupId, Name = "Robado", TournamentId = data.TournamentId, AdminId = "x", Code = "x" })
        });

        Assert.AreEqual(HttpStatusCode.Forbidden, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task Group_admin_can_edit_his_group()
    {
        var data = await CreateMatchWithPredictionAsync();

        var response = await data.OwnerClient.PutAsJsonAsync("api/groups/full",
            new GroupDTO { Id = data.GroupId, Name = "Nuevo nombre", TournamentId = data.TournamentId, AdminId = data.OwnerId, Code = "x", IsActive = true });

        Assert.AreEqual(HttpStatusCode.OK, response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    [TestMethod]
    public async Task Inactive_member_cannot_edit_prediction()
    {
        var data = await CreateMatchWithPredictionAsync(memberIsActive: false);

        var response = await data.OwnerClient.PutAsJsonAsync("api/predictions/full", data.Edit(3, 2));

        Assert.AreEqual(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.AreEqual(1, (await FindPredictionAsync(data.PredictionId)).GoalsLocal);
    }

    [TestMethod]
    [DataRow("api/groups/all")]
    [DataRow("api/groups/{group}")]
    [DataRow("api/groups/CheckPredictionsForAllMatches/{group}")]
    public async Task Groups_require_login(string url)
    {
        var data = await CreateMatchWithPredictionAsync();
        url = url.Replace("{group}", data.GroupId.ToString());

        var anonymous = await CreateClient().GetAsync(url);
        var member = await data.OwnerClient.GetAsync(url);

        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, member.StatusCode);
    }

    // ---------- 6. Lista de usuarios solo para administradores ----------

    [TestMethod]
    [DataRow("api/accounts/paginated")]
    [DataRow("api/accounts/totalRecordsPaginated")]
    public async Task Only_admin_can_list_users(string url)
    {
        var (user, _) = await LoginAsNewUserAsync(UserType.User);
        var (admin, _) = await LoginAsNewUserAsync(UserType.Admin);

        var forbidden = await user.GetAsync(url);
        var allowed = await admin.GetAsync(url);

        Assert.AreEqual(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, allowed.StatusCode);
    }

    // ---------- 7. Pronósticos ajenos: ocultos hasta el bloqueo ----------

    [TestMethod]
    [DataRow("api/predictions/positions?id={group}")]
    [DataRow("api/predictions/totalRecordsForPositionsPaginated?id={group}")]
    public async Task Positions_require_login(string url)
    {
        var data = await CreateMatchWithPredictionAsync();
        url = url.Replace("{group}", data.GroupId.ToString());

        var anonymous = await CreateClient().GetAsync(url);
        var member = await data.OwnerClient.GetAsync(url);

        Assert.AreEqual(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, member.StatusCode);
    }

    [TestMethod]
    [DataRow(11, false, 0)]
    [DataRow(9, false, 1)]
    [DataRow(1440, true, 1)]
    public async Task Other_predictions_are_hidden_until_the_match_locks(int minutesLeft, bool hasResult, int visible)
    {
        var data = await CreateMatchWithPredictionAsync();
        await ChangeMatchAsync(data.MatchId, minutesLeft, hasResult);
        var (member, memberId) = await LoginAsNewUserAsync(UserType.User);
        await AddMemberAsync(data.GroupId, memberId);

        Assert.AreEqual(visible, await CountMatchPredictionsAsync(member, data));
        Assert.AreEqual(1, await CountMatchPredictionsAsync(data.OwnerClient, data));
    }

    [TestMethod]
    public async Task Only_members_and_admins_see_the_predictions_of_a_group()
    {
        var data = await CreateMatchWithPredictionAsync();
        await ChangeMatchAsync(data.MatchId, minutesLeft: 5);
        var (stranger, _) = await LoginAsNewUserAsync(UserType.User);
        var (admin, _) = await LoginAsNewUserAsync(UserType.Admin);

        Assert.AreEqual(0, await CountMatchPredictionsAsync(stranger, data));
        Assert.AreEqual(1, await CountMatchPredictionsAsync(admin, data));
    }

    [TestMethod]
    public async Task Prediction_by_id_is_only_for_its_owner()
    {
        var data = await CreateMatchWithPredictionAsync();
        var (other, _) = await LoginAsNewUserAsync(UserType.User);
        var url = $"api/predictions/{data.PredictionId}";

        Assert.AreEqual(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, (await data.OwnerClient.GetAsync(url)).StatusCode);
    }

    [TestMethod]
    public async Task Only_admin_can_list_all_predictions()
    {
        var (user, _) = await LoginAsNewUserAsync(UserType.User);
        var (admin, _) = await LoginAsNewUserAsync(UserType.Admin);

        Assert.AreEqual(HttpStatusCode.Forbidden, (await user.GetAsync("api/predictions")).StatusCode);
        Assert.AreEqual(HttpStatusCode.OK, (await admin.GetAsync("api/predictions")).StatusCode);
    }

    // ---------- utilidades ----------

    // Comprueba además que el total que usa el paginador coincida con la lista.
    private static async Task<int> CountMatchPredictionsAsync(HttpClient client, MatchData data)
    {
        var query = $"?id={data.GroupId}&id2={data.MatchId}";
        var list = await client.GetFromJsonAsync<List<PredictionDTO>>("api/predictions/paginatedAllPredictions" + query);
        var total = await client.GetFromJsonAsync<int>("api/predictions/totalRecordsPaginatedAllPredictions" + query);
        Assert.AreEqual(list!.Count, total);
        return total;
    }

    private static async Task ChangeMatchAsync(int matchId, int minutesLeft, bool hasResult = false)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DataContext>();
        var match = await context.Matches.SingleAsync(x => x.Id == matchId);
        match.Date = DateTime.UtcNow.AddMinutes(minutesLeft);
        if (hasResult)
        {
            match.GoalsLocal = 1;
            match.GoalsVisitor = 0;
        }
        await context.SaveChangesAsync();
    }

    private static HttpClient CreateClient() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost"),
        AllowAutoRedirect = false
    });

    private static async Task<(HttpClient Client, string UserId)> LoginAsNewUserAsync(UserType userType)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        string userId;
        using (var scope = _factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var user = new User
            {
                FirstName = "Test",
                LastName = "User",
                Email = email,
                UserName = email,
                EmailConfirmed = true,
                UserType = userType,
                CountryId = _countryId,
                Country = null!
            };
            var created = await users.CreateAsync(user, Password);
            Assert.IsTrue(created.Succeeded, string.Join(";", created.Errors.Select(x => x.Description)));
            userId = user.Id;
        }

        var client = CreateClient();
        var response = await client.PostAsJsonAsync("api/accounts/Login", new LoginDTO { Email = email, Password = Password });
        response.EnsureSuccessStatusCode();
        var token = await response.Content.ReadFromJsonAsync<TokenDTO>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token!.Token);
        return (client, userId);
    }

    private static async Task AssertRegistrationResultAsync(HttpClient client, UserType? requested, UserType expected)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var body = new Dictionary<string, object>
        {
            ["firstName"] = "Nuevo",
            ["lastName"] = "Usuario",
            ["email"] = email,
            ["userName"] = email,
            ["password"] = Password,
            ["passwordConfirm"] = Password,
            ["language"] = "es",
            ["countryId"] = _countryId,
            ["country"] = new { id = _countryId, name = "Guatemala" }
        };
        if (requested != null)
        {
            body["userType"] = (int)requested.Value;
        }

        var response = await client.PostAsJsonAsync("api/accounts/CreateUser", body);

        Assert.AreEqual(HttpStatusCode.NoContent, response.StatusCode, await response.Content.ReadAsStringAsync());
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var user = await users.FindByEmailAsync(email);
        Assert.AreEqual(expected, user!.UserType);
        CollectionAssert.AreEqual(new[] { expected.ToString() }, (await users.GetRolesAsync(user)).ToArray());
    }

    private static async Task<HubConnection> ConnectHubAsync(HttpClient client)
    {
        var token = client.DefaultRequestHeaders.Authorization!.Parameter;
        var connection = new HubConnectionBuilder()
            .WithUrl(new Uri(client.BaseAddress!, HubEvents.Path), options =>
            {
                options.HttpMessageHandlerFactory = _ => _factory.Server.CreateHandler();
                options.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
                options.AccessTokenProvider = () => Task.FromResult(token);
            })
            .Build();
        await connection.StartAsync();
        return connection;
    }

    private static async Task<int> AddMemberAsync(int groupId, string userId)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DataContext>();
        var userGroup = new UserGroup { GroupId = groupId, UserId = userId };
        context.UserGroups.Add(userGroup);
        await context.SaveChangesAsync();
        return userGroup.Id;
    }

    private sealed record MatchData(HttpClient OwnerClient, string OwnerId, int TournamentId, int GroupId,
        int MatchId, int LocalId, int VisitorId, int PredictionId, int UserGroupId)
    {
        public PredictionDTO Edit(int local, int visitor) => new()
        {
            Id = PredictionId,
            TournamentId = TournamentId,
            GroupId = GroupId,
            MatchId = MatchId,
            UserId = OwnerId,
            GoalsLocal = local,
            GoalsVisitor = visitor
        };
    }

    private static async Task<MatchData> CreateMatchWithPredictionAsync(bool memberIsActive = true)
    {
        var (client, ownerId) = await LoginAsNewUserAsync(UserType.User);
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DataContext>();
        var suffix = Guid.NewGuid().ToString("N")[..8];

        var local = new Team { Name = $"Local {suffix}", CountryId = _countryId };
        var visitor = new Team { Name = $"Visita {suffix}", CountryId = _countryId };
        var tournament = new Tournament { Name = $"Torneo {suffix}", IsActive = true };
        var match = new Match
        {
            Tournament = tournament,
            Local = local,
            Visitor = visitor,
            Date = DateTime.UtcNow.AddDays(1),
            IsActive = true
        };
        var group = new Group
        {
            Name = $"Grupo {suffix}",
            Code = suffix[..6],
            AdminId = ownerId,
            Tournament = tournament,
            IsActive = true
        };
        var prediction = new Prediction
        {
            Tournament = tournament,
            Group = group,
            Match = match,
            UserId = ownerId,
            GoalsLocal = 1,
            GoalsVisitor = 0
        };
        var member = new UserGroup { Group = group, UserId = ownerId, IsActive = memberIsActive };
        context.Predictions.Add(prediction);
        context.UserGroups.Add(member);
        await context.SaveChangesAsync();

        return new MatchData(client, ownerId, tournament.Id, group.Id, match.Id, local.Id, visitor.Id, prediction.Id, member.Id);
    }

    private static async Task<UserGroup> FindMemberAsync(int id)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DataContext>();
        return await context.UserGroups.AsNoTracking().SingleAsync(x => x.Id == id);
    }

    private static async Task<Prediction> FindPredictionAsync(int id)
    {
        using var scope = _factory.Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DataContext>();
        return await context.Predictions.AsNoTracking().SingleAsync(x => x.Id == id);
    }

    private sealed class NoMailHelper : IMailHelper
    {
        public Task<ActionResponse<string>> SendMailAsync(string toName, string toEmail, string subject, string body, string language) =>
            Task.FromResult(new ActionResponse<string> { WasSuccess = true });
    }
}
