using MatFamily.Data;
using MatFamily.Domain.Photos;
using MatFamily.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>The photos of a circle: checked and without the data of the camera (<see cref="Pictures"/>), readable for the members of the circle only.</summary>
public sealed class PhotoService(MatFamilyDb db, IFamilyHost host)
{
    /// <summary>Pages and apps make a photo smaller before they send it; this is for those that cannot.</summary>
    public const int MaxBytes = 15 * 1024 * 1024;

    /// <summary>A new photo from its bytes, not saved yet.</summary>
    /// <param name="before">The bytes of the photos made just before for the same record, not saved either: all of them must fit into the person's space.</param>
    public async Task<Outcome<Photo>> MakeAsync(FamilyContext family, byte[] bytes, long before = 0, CancellationToken ct = default)
    {
        if (bytes.Length > MaxBytes)
        {
            return Problems.At("Photos", "Photos.TooBig", MaxBytes / 1024 / 1024);
        }

        if (Pictures.Read(bytes) is not { } picture)
        {
            return Problems.At("Photos", "Photos.Unknown");
        }

        if (await host.StorageProblemAsync(family.PersonId, before + picture.Bytes.Length, ct) is { } full)
        {
            return new Problem("Photos", full);
        }

        return new Photo
        {
            CircleId = family.CircleId,
            ContentType = picture.ContentType,
            Size = picture.Bytes.Length,
            Width = picture.Width,
            Height = picture.Height,
            Content = new PhotoContent { Bytes = picture.Bytes },
        };
    }

    /// <summary>The bytes of uploaded files; one that is too big comes as so many bytes that <see cref="Make"/> says so.</summary>
    public static async Task<IReadOnlyList<byte[]>> ReadAsync(IEnumerable<IFormFile> files, CancellationToken ct = default)
    {
        var list = new List<byte[]>();
        foreach (var file in files.Where(f => f.Length > 0).Take(BoardService.MaxPhotos + 1))
        {
            if (file.Length > MaxBytes)
            {
                list.Add(new byte[MaxBytes + 1]);
                continue;
            }

            using var buffer = new MemoryStream((int)file.Length);
            await file.CopyToAsync(buffer, ct);
            list.Add(buffer.ToArray());
        }

        return list;
    }

    /// <summary>A photo with its bytes, for a member of its circle; null for anybody else.</summary>
    public Task<Photo?> ReadAsync(long personId, long id, CancellationToken ct = default)
        => db.Photos.AsNoTracking().Include(p => p.Content)
            .FirstOrDefaultAsync(p => p.Id == id && db.Members.Any(m => m.CircleId == p.CircleId && m.PersonId == personId) && db.Circles.Any(c => c.Id == p.CircleId), ct);
}
