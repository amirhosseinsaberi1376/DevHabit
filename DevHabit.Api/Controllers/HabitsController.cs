using System.Dynamic;
using System.Linq.Expressions;
using System.Runtime.InteropServices;
using Asp.Versioning;
using DevHabit.Api.Database;
using DevHabit.Api.DTOs.Common;
using DevHabit.Api.DTOs.Habits;
using DevHabit.Api.Entities;
using DevHabit.Api.Services;
using DevHabit.Api.Services.Sorting;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.JsonPatch;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DevHabit.Api.Controllers;

[ApiController]
[Route("habits")]
[ApiVersion(1.0)]
public sealed class HabitsController(ApplicationDbContext dbContext, LinkService linkService): ControllerBase
{
    [HttpGet]
    public async Task<ActionResult> GetHabits(
      [FromQuery] HabitQueryParameters queryParameters,
      SortMappingProvider sortMappingProvider,
      DataShapingService dataShapingService
        )
    {
        if(!dataShapingService.Validate<HabitWithTagsDto>(queryParameters.Fields))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                detail: "The provided data shaping fields aren't valid"
                );
        }

        queryParameters.Search ??= queryParameters.Search?.Trim().ToLower();

        SortMapping[] sortMappings = sortMappingProvider.GetMappings<HabitDto, Habit>();

        IQueryable<HabitDto> habitsQuery = dbContext.Habits
            .Where(h => queryParameters.Search == null || h.Name.ToLower().Contains(queryParameters.Search)
            || h.Description != null && h.Description.ToLower().Contains(queryParameters.Search))
            .Where(h => queryParameters.Type == null || h.Type == queryParameters.Type)
            .Where(h => queryParameters.Status == null || h.Status == queryParameters.Status)
            .ApplySort(queryParameters.Sort, sortMappings)
            .Select(HabitQueries.ProjectToDto());

        int totalCount = await habitsQuery.CountAsync();

        List<HabitDto> habits = await habitsQuery
            .Skip((queryParameters.Page - 1) * queryParameters.PageSize)
            .Take(queryParameters.PageSize)
            .ToListAsync();

        bool includeLinks = queryParameters.Accept == CustomMediaTypeNames.Application.HateoasJson;

        var paginationResult = new PaginationResult<ExpandoObject>
        {
            Items = dataShapingService.ShapeCollectionData(habits,
            queryParameters.Fields,
            includeLinks ? h => CreateLinksForHabit(h.Id, queryParameters.Fields): null),
            Page = queryParameters.Page,
            PageSize = queryParameters.PageSize,
            TotalCount = totalCount,
        };

        if(includeLinks)
        {
        paginationResult.Links = CreateLinksForHabits(queryParameters, paginationResult.HasNextPage, paginationResult.HasPreviousPage);
        }

        return Ok(paginationResult);
    }

    [HttpGet("{id}")]
    [MapToApiVersion(1.0)]
    public async Task<ActionResult> GetHabit(string id,
        string? fields,
        [FromHeader(Name ="Accept")]
        string? accept,
        DataShapingService dataShapingService)
    {
        if(!dataShapingService.Validate<HabitDto>(fields))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                detail: "Invalid fields provided"
                );
        }

        HabitWithTagsDto? habit = await dbContext.Habits.Where(h => h.Id == id)
            .Select(HabitQueries.ProjectWithTagsToDto()).FirstOrDefaultAsync();

        if(habit is null)
        {
            return NotFound();
        }

        ExpandoObject shapedHabitDto = dataShapingService.ShapeData(habit, fields);

        bool includeLinks = accept == CustomMediaTypeNames.Application.HateoasJson;

        if (includeLinks)
        {

            List<LinkDto> links = CreateLinksForHabit(id, fields);

            shapedHabitDto.TryAdd("links", links);

        }

        return Ok(shapedHabitDto);

    }

    [HttpGet("{id}")]
    [ApiVersion(2.0)]
    public async Task<ActionResult> GetHabitV2(string id,
        string? fields,
        [FromHeader(Name ="Accept")]
        string? accept,
        DataShapingService dataShapingService)
    {
        if (!dataShapingService.Validate<HabitDto>(fields))
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                detail: "Invalid fields provided"
                );
        }

        HabitWithTagsDtoV2? habit = await dbContext.Habits.Where(h => h.Id == id)
            .Select(HabitQueries.ProjectWithTagsToDtoV2()).FirstOrDefaultAsync();

        if (habit is null)
        {
            return NotFound();
        }

        ExpandoObject shapedHabitDto = dataShapingService.ShapeData(habit, fields);

        bool includeLinks = accept == CustomMediaTypeNames.Application.HateoasJson;

        if (includeLinks)
        {

            List<LinkDto> links = CreateLinksForHabit(id, fields);

            shapedHabitDto.TryAdd("links", links);

        }

        return Ok(shapedHabitDto);

    }

    [HttpPost]
    public async Task<ActionResult<HabitDto>> CreateHabit(CreateHabitDto createHabitDto, IValidator<CreateHabitDto> validator)
    {
        await validator.ValidateAndThrowAsync(createHabitDto);


        Habit habit = createHabitDto.ToEntity();

        dbContext.Habits.Add(habit);

        await dbContext.SaveChangesAsync();

        HabitDto habitDto = habit.ToDto();
        habitDto.Links = CreateLinksForHabit(habit.Id, null);

        return CreatedAtAction(nameof(GetHabit), new { id = habitDto.Id }, habitDto);
    }

    [HttpPut("{id}")]
    public async Task<ActionResult> UpdateHabit(string id, UpdateHabitDto updateHabitDto)
    {
        Habit habit = await dbContext.Habits.FirstOrDefaultAsync(h => h.Id == id);

        if(habit is null)
        {
            return NotFound();
        }

        habit.UpdateFromDto(updateHabitDto);

        await dbContext.SaveChangesAsync();

        return NoContent();
    }

    [HttpPatch("{id}")]
    public async Task<ActionResult> PatchHabit(string id, JsonPatchDocument<HabitDto> patchDocument)
    {
        Habit? habit = await dbContext.Habits.FirstOrDefaultAsync(h => h.Id == id);

        if(habit is null)
        {
            return NotFound();
        }

        HabitDto habitDto = habit.ToDto();

        patchDocument.ApplyTo(habitDto, ModelState);

        if(!TryValidateModel(habitDto))
        {
            return ValidationProblem(ModelState);
        }

        habit.Name = habitDto.Name;
        habit.Description = habitDto.Description;
        habit.UpdatedAtUtc = DateTime.UtcNow;

        await dbContext.SaveChangesAsync();

        return NoContent();
    }

    [HttpDelete("{id}")]
    public async Task<ActionResult> DeleteHabit(string id)
    {
        Habit? habit = await dbContext.Habits.FirstOrDefaultAsync(h => h.Id == id);

        if(habit is null)
        {
            return NotFound();
        }

        dbContext.Habits.Remove(habit);

        await dbContext.SaveChangesAsync();

        return NoContent();
    }

    private List<LinkDto> CreateLinksForHabits(HabitQueryParameters parameters, bool hasNextPage, bool hasPreviousPage)
    {
        List<LinkDto> links = [
               linkService.Create(nameof(GetHabits), "self", HttpMethods.Get,new {
                page = parameters.Page,
                pageSize = parameters.PageSize,
                fields = parameters.Fields,
                q = parameters.Search,
                sort = parameters.Sort,
                type = parameters.Type,
                status = parameters.Status
               }),
                linkService.Create(nameof(CreateHabit), "create", HttpMethods.Post)
            ];
        if(hasNextPage)
        {
            links.Add(linkService.Create(nameof(GetHabits), "next-page", HttpMethods.Get, new
            {
                page = parameters.Page + 1,
                pageSize = parameters.PageSize,
                fields = parameters.Fields,
                q = parameters.Search,
                sort = parameters.Sort,
                type = parameters.Type,
                status = parameters.Status
            }));
        }

        if(hasPreviousPage)
        {
            links.Add(
                linkService.Create(nameof(GetHabits), "previous-page", HttpMethods.Get, new
                {
                    page = parameters.Page - 1,
                    pageSize = parameters.PageSize,
                    fields = parameters.Fields,
                    q = parameters.Search,
                    sort = parameters.Sort,
                    type = parameters.Type,
                    status = parameters.Status
                })
                );
        }

        return links;
    }

    private List<LinkDto> CreateLinksForHabit(string id, string? fields)
    {
        List<LinkDto> links = [
        linkService.Create(nameof(GetHabit), "self", HttpMethods.Get, new {id, fields}),
            linkService.Create(nameof(UpdateHabit), "update", HttpMethods.Put, new {id}),
            linkService.Create(nameof(PatchHabit), "patch", HttpMethods.Patch, new {id}),
            linkService.Create(nameof(DeleteHabit), "delete", HttpMethods.Delete, new {id}),
            linkService.Create(nameof(HabitTagsController.UpsertHabitTags), "upsert-tags", HttpMethods.Put,new {HabitId = id}, "HabitTags")
        ];

        return links;
    }
}
