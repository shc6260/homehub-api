using HomeHub.Api.Data;
using HomeHub.Api.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace HomeHub.Api.Controllers;

[ApiController]
[Route("api/import-sources")]
public sealed class ImportSourcesController(HomeHubDbContext db) : ControllerBase
{
    [HttpGet]
    public Task<List<ImportSourceDto>> Get(CancellationToken cancellationToken) =>
        db.ImportSources.AsNoTracking().OrderBy(source => source.Name).ThenBy(source => source.Id)
            .Select(source => new ImportSourceDto(source.Id, source.Name)).ToListAsync(cancellationToken);
}
