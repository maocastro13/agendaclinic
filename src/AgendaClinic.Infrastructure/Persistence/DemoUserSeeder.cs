using AgendaClinic.Application.Abstractions;
using AgendaClinic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace AgendaClinic.Infrastructure.Persistence;

/// <summary>
/// Public demo accounts, one per role. They are created at startup (not in a migration) because password hashes
/// are salted and would change the model on every build. The password is public on purpose: it is a demo.
/// </summary>
public static class DemoUsers
{
    /// <summary>Password of every demo account.</summary>
    public const string Password = "Demo2026!";

    /// <summary>Admin, home clinic Chicó.</summary>
    public const string Admin = "admin@agendaclinic.demo";
    /// <summary>Front desk of Chicó.</summary>
    public const string ReceptionChico = "recepcion.chico@agendaclinic.demo";
    /// <summary>Front desk of Usaquén.</summary>
    public const string ReceptionUsaquen = "recepcion.usaquen@agendaclinic.demo";
    /// <summary>Front desk of Salitre.</summary>
    public const string ReceptionSalitre = "recepcion.salitre@agendaclinic.demo";
    /// <summary>Dra. Laura Pérez (doctor 1), works in Chicó and Usaquén.</summary>
    public const string DoctorPerez = "dra.perez@agendaclinic.demo";
    /// <summary>Dr. Rincón (doctor 2), works in Chicó and Salitre.</summary>
    public const string DoctorRincon = "dr.rincon@agendaclinic.demo";
}

/// <summary>Creates the <see cref="DemoUsers"/> accounts that are missing.</summary>
public sealed class DemoUserSeeder(AgendaDbContext db, IPasswordHasher hasher)
{
    /// <summary>Adds the demo accounts that do not exist yet; existing accounts are left untouched.</summary>
    public async Task SeedAsync(CancellationToken ct = default)
    {
        var accounts = new[]
        {
            (DemoUsers.Admin, "Administración AgendaClinic", UserRole.Admin, 1, (int?)null),
            (DemoUsers.ReceptionChico, "Recepción Chicó", UserRole.Reception, 1, null),
            (DemoUsers.ReceptionUsaquen, "Recepción Usaquén", UserRole.Reception, 2, null),
            (DemoUsers.ReceptionSalitre, "Recepción Salitre", UserRole.Reception, 3, null),
            (DemoUsers.DoctorPerez, "Dra. Laura Pérez", UserRole.Doctor, 1, 1),
            (DemoUsers.DoctorRincon, "Dr. Andrés Rincón", UserRole.Doctor, 1, 2),
        };

        var existing = await db.Users.Select(u => u.Email).ToListAsync(ct);
        var hash = hasher.Hash(DemoUsers.Password);
        foreach (var (email, name, role, clinicId, doctorId) in accounts)
        {
            if (!existing.Contains(email))
            {
                db.Users.Add(new UserAccount
                {
                    Email = email,
                    DisplayName = name,
                    PasswordHash = hash,
                    Role = role,
                    ClinicId = clinicId,
                    DoctorId = doctorId,
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
