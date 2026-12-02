using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using DoggoDex.Shared.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Controllers;

[ApiController]
[Route("api/owners")]
public class OwnersController(AppDbContext db) : ControllerBase
{
    [HttpPost]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType<OwnerResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<OwnerResponse>> Create(OwnerUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ProblemDetails { Title = "Owner name is required." });

        var userId = User.GetUserId();

        if (await db.Owners.AnyAsync(o => o.UserId == userId))
            return Conflict(new ProblemDetails { Title = "You already have an owner profile." });

        var owner = new Owner
        {
            UserId = userId,
            Name = request.Name.Trim(),
            Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim(),
            ProfilePhotoUrl = string.IsNullOrWhiteSpace(request.ProfilePhotoUrl) ? null : request.ProfilePhotoUrl.Trim()
        };

        db.Owners.Add(owner);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = owner.Id }, ToResponse(owner));
    }

    [HttpGet("me")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType<OwnerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OwnerResponse>> GetMine()
    {
        var userId = User.GetUserId();

        var owner = await db.Owners
            .AsNoTracking()
            .Include(o => o.Dogs)
            .FirstOrDefaultAsync(o => o.UserId == userId);

        return owner is null ? NotFound() : Ok(ToResponse(owner));
    }

    [HttpPut("me")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType<OwnerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OwnerResponse>> UpdateMine(OwnerUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ProblemDetails { Title = "Owner name is required." });

        var userId = User.GetUserId();

        var owner = await db.Owners
            .Include(o => o.Dogs)
            .FirstOrDefaultAsync(o => o.UserId == userId);

        if (owner is null)
            return NotFound();

        owner.Name = request.Name.Trim();
        owner.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        owner.ProfilePhotoUrl = string.IsNullOrWhiteSpace(request.ProfilePhotoUrl) ? null : request.ProfilePhotoUrl.Trim();

        await db.SaveChangesAsync();
        return Ok(ToResponse(owner));
    }

    [HttpDelete("me")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteMine()
    {
        var userId = User.GetUserId();
        var owner = await db.Owners.FirstOrDefaultAsync(o => o.UserId == userId);
        if (owner is null)
            return NotFound();

        db.Owners.Remove(owner);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<OwnerResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<OwnerResponse>> GetById(Guid id)
    {
        var owner = await db.Owners
            .AsNoTracking()
            .Include(o => o.Dogs)
            .FirstOrDefaultAsync(o => o.Id == id);

        return owner is null ? NotFound() : Ok(ToResponse(owner));
    }

    [HttpGet("{id:guid}/dogs")]
    [AllowAnonymous]
    [ProducesResponseType<List<DogSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<DogSummaryResponse>>> GetOwnerDogs(Guid id)
    {
        var exists = await db.Owners.AsNoTracking().AnyAsync(o => o.Id == id);
        if (!exists)
            return NotFound();

        var dogs = await db.Dogs
            .AsNoTracking()
            .Where(d => d.OwnerId == id)
            .OrderBy(d => d.Name)
            .Select(d => new DogSummaryResponse
            {
                Id = d.Id,
                Name = d.Name,
                Breed = d.Breed,
                Age = d.Age,
                ProfilePhotoUrl = d.ProfilePhotoUrl,
                Slug = d.Slug,
                AggregateRating = d.AggregateRating,
                ReviewCount = d.ReviewCount
            })
            .ToListAsync();

        return Ok(dogs);
    }

    private static OwnerResponse ToResponse(Owner o) => new()
    {
        Id = o.Id,
        UserId = o.UserId,
        Name = o.Name,
        Bio = o.Bio,
        ProfilePhotoUrl = o.ProfilePhotoUrl,
        Slug = o.Slug,
        ShareableId = o.ShareableID,
        AggregateRating = o.AggregateRating,
        ReviewCount = o.ReviewCount,
        Dogs = o.Dogs
            .OrderBy(d => d.Name)
            .Select(d => new DogSummaryResponse
            {
                Id = d.Id,
                Name = d.Name,
                Breed = d.Breed,
                Age = d.Age,
                ProfilePhotoUrl = d.ProfilePhotoUrl,
                Slug = d.Slug,
                AggregateRating = d.AggregateRating,
                ReviewCount = d.ReviewCount
            })
            .ToList()
    };
}