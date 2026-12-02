using DoggoDex.Api.Auth;
using DoggoDex.Api.Infrastructure;
using DoggoDex.Api.Models;
using DoggoDex.Shared.Profiles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace DoggoDex.Api.Controllers;

[ApiController]
[Route("api/dogs")]
public class DogsController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<List<DogResponse>>(StatusCodes.Status200OK)]
    public async Task<ActionResult<List<DogResponse>>> GetAll([FromQuery] Guid? ownerId = null)
    {
        var query = db.Dogs
            .AsNoTracking()
            .Include(d => d.Owner)
            .AsQueryable();

        if (ownerId.HasValue)
            query = query.Where(d => d.OwnerId == ownerId.Value);

        var dogs = await query
            .OrderBy(d => d.Name)
            .ToListAsync();

        return Ok(dogs.Select(ToResponse).ToList());
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    [ProducesResponseType<DogResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DogResponse>> GetById(Guid id)
    {
        var dog = await db.Dogs
            .AsNoTracking()
            .Include(d => d.Owner)
            .FirstOrDefaultAsync(d => d.Id == id);

        return dog is null ? NotFound() : Ok(ToResponse(dog));
    }

    [HttpPost]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType<DogResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<DogResponse>> Create(DogUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ProblemDetails { Title = "Dog name is required." });

        if (request.Age is < 0 or > 35)
            return BadRequest(new ProblemDetails { Title = "Age must be between 0 and 35." });

        var userId = User.GetUserId();
        var owner = await db.Owners.FirstOrDefaultAsync(o => o.UserId == userId);
        if (owner is null)
            return BadRequest(new ProblemDetails { Title = "Create an owner profile before adding a dog." });

        var dog = new Dog
        {
            OwnerId = owner.Id,
            Name = request.Name.Trim(),
            Breed = string.IsNullOrWhiteSpace(request.Breed) ? null : request.Breed.Trim(),
            Age = request.Age,
            ProfilePhotoUrl = string.IsNullOrWhiteSpace(request.ProfilePhotoUrl) ? null : request.ProfilePhotoUrl.Trim(),
            Owner = owner
        };

        db.Dogs.Add(dog);
        await db.SaveChangesAsync();

        return CreatedAtAction(nameof(GetById), new { id = dog.Id }, ToResponse(dog));
    }

    [HttpPut("{id:guid}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType<DogResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DogResponse>> Update(Guid id, DogUpsertRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new ProblemDetails { Title = "Dog name is required." });

        if (request.Age is < 0 or > 35)
            return BadRequest(new ProblemDetails { Title = "Age must be between 0 and 35." });

        var userId = User.GetUserId();
        var owner = await db.Owners.AsNoTracking().FirstOrDefaultAsync(o => o.UserId == userId);
        if (owner is null)
            return NotFound(new ProblemDetails { Title = "Owner profile not found." });

        var dog = await db.Dogs
            .Include(d => d.Owner)
            .FirstOrDefaultAsync(d => d.Id == id);

        if (dog is null)
            return NotFound();

        if (dog.OwnerId != owner.Id)
            return Forbid();

        dog.Name = request.Name.Trim();
        dog.Breed = string.IsNullOrWhiteSpace(request.Breed) ? null : request.Breed.Trim();
        dog.Age = request.Age;
        dog.ProfilePhotoUrl = string.IsNullOrWhiteSpace(request.ProfilePhotoUrl) ? null : request.ProfilePhotoUrl.Trim();

        await db.SaveChangesAsync();
        return Ok(ToResponse(dog));
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Policy = Policies.OwnerOnly)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete(Guid id)
    {
        var userId = User.GetUserId();
        var owner = await db.Owners.AsNoTracking().FirstOrDefaultAsync(o => o.UserId == userId);
        if (owner is null)
            return NotFound(new ProblemDetails { Title = "Owner profile not found." });

        var dog = await db.Dogs.FirstOrDefaultAsync(d => d.Id == id);
        if (dog is null)
            return NotFound();

        if (dog.OwnerId != owner.Id)
            return Forbid();

        db.Dogs.Remove(dog);
        await db.SaveChangesAsync();
        return NoContent();
    }

    private static DogResponse ToResponse(Dog d) => new()
    {
        Id = d.Id,
        OwnerId = d.OwnerId,
        Name = d.Name,
        Breed = d.Breed,
        Age = d.Age,
        ProfilePhotoUrl = d.ProfilePhotoUrl,
        Slug = d.Slug,
        ShareableId = d.ShareableID,
        AggregateRating = d.AggregateRating,
        ReviewCount = d.ReviewCount,
        Owner = new OwnerSummaryResponse
        {
            Id = d.Owner.Id,
            Name = d.Owner.Name,
            Bio = d.Owner.Bio,
            ProfilePhotoUrl = d.Owner.ProfilePhotoUrl,
            Slug = d.Owner.Slug,
            AggregateRating = d.Owner.AggregateRating,
            ReviewCount = d.Owner.ReviewCount
        }
    };
}