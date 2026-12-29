using MatFamily.Data;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>The pin board: posts with photos, comments and likes. A post is its author's; an administrator may remove it.</summary>
public sealed class BoardService(MatFamilyDb db, PhotoService photos)
{
    public const int PageSize = 20;
    public const int MaxPhotos = 10;

    private IQueryable<Post> Posts(FamilyContext family)
        => db.Posts.Where(p => p.CircleId == family.CircleId).Include(p => p.Photos.OrderBy(x => x.Id)).Include(p => p.Likes)
            .Include(p => p.Comments.OrderBy(c => c.Id)).AsSplitQuery();

    /// <summary>The newest posts, <paramref name="before"/> an id for the next page; one more than asked for tells whether there are older ones.</summary>
    public async Task<(List<Post> Posts, bool More)> PageAsync(FamilyContext family, long? before = null, int count = PageSize, CancellationToken ct = default)
    {
        count = Math.Clamp(count, 1, 50);
        var list = await Posts(family).AsNoTracking().Where(p => before == null || p.Id < before).OrderByDescending(p => p.Id).Take(count + 1).ToListAsync(ct);
        return (list.Take(count).ToList(), list.Count > count);
    }

    public Task<Post?> FindAsync(FamilyContext family, long id, CancellationToken ct = default) => Posts(family).FirstOrDefaultAsync(p => p.Id == id, ct);

    /// <summary>Pins a post; it needs words or a photo.</summary>
    public async Task<Outcome<Post>> AddAsync(FamilyContext family, string? text, IReadOnlyList<byte[]> pictures, CancellationToken ct = default)
    {
        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var words = (text ?? string.Empty).ReplaceLineEndings("\n").Trim();
        if (words.Length == 0 && pictures.Count == 0)
        {
            return Problems.At("Text", "Board.Empty");
        }

        if (words.Length > Post.MaxLength)
        {
            return Problems.At("Text", "Problem.TooLong", Post.MaxLength);
        }

        if (pictures.Count > MaxPhotos)
        {
            return Problems.At("Photos", "Board.TooManyPhotos", MaxPhotos);
        }

        var post = new Post { CircleId = family.CircleId, AuthorId = family.Me.Id, Text = words };
        foreach (var bytes in pictures)
        {
            var photo = await photos.MakeAsync(family, bytes, post.Photos.Sum(p => p.Size), ct);
            if (!photo.Ok)
            {
                return photo.Problem!;
            }

            post.Photos.Add(photo.Value!);
        }

        db.Posts.Add(post);
        await db.SaveChangesAsync(ct);
        return (await FindAsync(family, post.Id, ct))!;
    }

    public async Task<Problem?> DeleteAsync(FamilyContext family, long id, CancellationToken ct = default)
    {
        if (await FindAsync(family, id, ct) is not { } post)
        {
            return Problems.Missing;
        }

        if (!family.CanRemove(post.AuthorId))
        {
            return Problems.Denied;
        }

        // the photos go at once: who deletes a picture wants it gone
        await db.Photos.IgnoreQueryFilters().Where(p => p.PostId == id).ExecuteDeleteAsync(ct);
        foreach (var photo in post.Photos.ToList())
        {
            db.Entry(photo).State = EntityState.Detached;
        }

        db.Posts.Remove(post);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Everybody comments, also a guest.</summary>
    public async Task<Outcome<PostComment>> CommentAsync(FamilyContext family, long postId, string? text, CancellationToken ct = default)
    {
        if (await FindAsync(family, postId, ct) is null)
        {
            return Problems.Missing;
        }

        var words = (text ?? string.Empty).ReplaceLineEndings("\n").Trim();
        if (CircleService.Check("Text", words, 2000) is { } problem)
        {
            return problem;
        }

        var comment = new PostComment { CircleId = family.CircleId, PostId = postId, AuthorId = family.Me.Id, Text = words };
        db.Comments.Add(comment);
        await db.SaveChangesAsync(ct);
        return comment;
    }

    public async Task<Problem?> DeleteCommentAsync(FamilyContext family, long id, CancellationToken ct = default)
    {
        if (await db.Comments.FirstOrDefaultAsync(c => c.Id == id && c.CircleId == family.CircleId, ct) is not { } comment)
        {
            return Problems.Missing;
        }

        if (!family.CanRemove(comment.AuthorId))
        {
            return Problems.Denied;
        }

        db.Comments.Remove(comment);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Likes a post or takes it back; answers how many like it now.</summary>
    public async Task<Outcome<int>> LikeAsync(FamilyContext family, long postId, bool on, CancellationToken ct = default)
    {
        if (await FindAsync(family, postId, ct) is not { } post)
        {
            return Problems.Missing;
        }

        var mine = post.Likes.FirstOrDefault(l => l.MemberId == family.Me.Id);
        if (on && mine is null)
        {
            post.Likes.Add(new PostLike { PostId = postId, MemberId = family.Me.Id });
        }
        else if (!on && mine is not null)
        {
            post.Likes.Remove(mine);
        }
        else
        {
            return post.Likes.Count;
        }

        db.Entry(post).Property(p => p.UpdateDate).IsModified = true; // the open windows hear of it
        await db.SaveChangesAsync(ct);
        return post.Likes.Count;
    }
}
