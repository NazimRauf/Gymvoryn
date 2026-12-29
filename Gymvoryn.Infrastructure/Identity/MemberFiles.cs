using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
namespace Gymvoryn.Infrastructure.Identity;

internal sealed record MemberUpload(Guid Id, string Category, string Data);
internal sealed record FileLimit;
internal sealed record StoredMemberFile(Guid Id, string Category, byte[] Content, string Digest);
internal static partial class MemberApi
{
    internal static byte[] ValidateFile(MemberUpload input, int limit)
    {
        if (input.Id == Guid.Empty || input.Data is not { Length: > 0 and <= 350000 }) throw new InvalidInput();
        byte[] bytes;
        try { bytes = Convert.FromBase64String(input.Data); } catch (FormatException) { throw new InvalidInput(); }
        if (bytes.Length == 0 || bytes.Length > limit || bytes.Length > 262144) throw new InvalidInput();
        if (input.Category == "photo")
        {
            // Only RGB24 samples are stored. They are never interpreted as an encoded image or a file.
            if (bytes.Length != 256 * 256 * 3) throw new InvalidInput();
        }
        else
        {
            if (input.Category is not ("agreement" or "consent" or "registration" or "guardian")) throw new InvalidInput();
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); } catch (DecoderFallbackException) { throw new InvalidInput(); }
            if (string.IsNullOrWhiteSpace(text) || text.StartsWith("MZ", StringComparison.Ordinal) || text.StartsWith("%PDF", StringComparison.Ordinal) ||
            text.StartsWith("#!", StringComparison.Ordinal) || text.Any(c => c == '<' || char.IsControl(c) && c is not ('\r' or '\n' or '\t'))) throw new InvalidInput();
        }
        return bytes;
    }
    private static void Files(RouteGroupBuilder root)
    {
        root.MapPost("/{member:guid}/files", (Guid member, MemberUpload file, IConfiguration config, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        Run(store, user, clock, true, async (w, p, branches) =>
        {
            var m = await Get(w, member, branches);
            if (m.Status == Domain.Members.MemberStatus.Archived) throw new AccessDenied();
            var content = ValidateFile(file, config.GetValue("Members:MaxFileBytes", 262144));
            var digest = Convert.ToHexString(SHA256.HashData(content));
            var count = await w.Db.Database.ExecuteSqlInterpolatedAsync($"""
 INSERT INTO public.member_files(tenant,id,member,branch,category,digest,content)
 VALUES({w.Scope},{file.Id},{member},{m.Branch},{file.Category},{digest},{content})
 ON CONFLICT DO NOTHING
 """, ct);
            if (count == 0 && !await w.Db.Database.SqlQuery<bool>($"""
 SELECT EXISTS(SELECT FROM public.member_files WHERE id={file.Id} AND member={member} AND digest={digest} AND category={file.Category}) AS "Value"
 """).SingleAsync(ct)) throw new DbUpdateConcurrencyException();
            w.Record("member.upload", file.Id);
            return new { file.Id, digest };
        }, ct)).WithMetadata(new FileLimit()).RequireAuthorization("members.update");
        root.MapGet("/{member:guid}/files/{id:guid}", (Guid member, Guid id, IdentityStore store, RequestIdentity user, TimeProvider clock, CancellationToken ct) =>
        Run(store, user, clock, false, async (w, p, branches) =>
        {
            if (p.Role is "Trainer" or "Accountant") throw new AccessDenied();
            var m = await Get(w, member, branches);
            var file = await w.Db.Database.SqlQuery<StoredMemberFile>($"""
 SELECT id AS "Id",category AS "Category",content AS "Content",digest AS "Digest"
 FROM public.member_files WHERE member={member} AND id={id} AND branch={m.Branch}
 """).SingleOrDefaultAsync(ct) ?? throw new MissingGym();
            if (file.Digest != Convert.ToHexString(SHA256.HashData(file.Content))) throw new InvalidInput();
            w.Record("member.download", id);
            return file;
        }, ct));
    }
}
