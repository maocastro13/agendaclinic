using AgendaClinic.Contracts;
using FluentValidation;

namespace AgendaClinic.Api.Validation;

// Boundary validation only: shape, lengths and formats of the request bodies, with the same limits as the
// database columns. Business rules (existing ids, required patient data, scheduling) stay in the
// Application/Domain layers, which answer with their own 400/409 responses.

/// <summary>Validates <see cref="CreateAppointmentRequest"/>.</summary>
public sealed class CreateAppointmentRequestValidator : AbstractValidator<CreateAppointmentRequest>
{
    /// <summary>Defines the rules.</summary>
    public CreateAppointmentRequestValidator()
    {
        RuleFor(r => r.DoctorId).GreaterThan(0).WithMessage("Seleccione un médico.");
        RuleFor(r => r.PatientId).GreaterThan(0).WithMessage("Seleccione un paciente.");
        RuleFor(r => r.ProcedureId).GreaterThan(0).WithMessage("Seleccione un procedimiento.");
        RuleFor(r => r.Start).NotEqual(default(DateTime)).WithMessage("Indique la fecha y hora de la cita.");
        RuleFor(r => r.Type).IsInEnum().WithMessage("El tipo de cita no es válido.");
        RuleFor(r => r.Notes).MaximumLength(ValidationLimits.Notes)
            .WithMessage($"Las notas admiten máximo {ValidationLimits.Notes} caracteres.");
        RuleFor(r => r.Services)
            .Must(s => s.Count <= ValidationLimits.ServicesPerAppointment)
            .WithMessage($"Se admiten máximo {ValidationLimits.ServicesPerAppointment} servicios adicionales.");
        RuleForEach(r => r.Services)
            .NotEmpty().WithMessage("Hay un servicio adicional vacío.")
            .MaximumLength(ValidationLimits.ServiceName)
            .WithMessage($"Cada servicio admite máximo {ValidationLimits.ServiceName} caracteres.");
    }
}

/// <summary>Validates <see cref="UpdateAppointmentRequest"/>.</summary>
public sealed class UpdateAppointmentRequestValidator : AbstractValidator<UpdateAppointmentRequest>
{
    /// <summary>Defines the rules.</summary>
    public UpdateAppointmentRequestValidator()
    {
        RuleFor(r => r.ProcedureId).GreaterThan(0).WithMessage("Seleccione un procedimiento.");
        RuleFor(r => r.Start).NotEqual(default(DateTime)).WithMessage("Indique la fecha y hora de la cita.");
        RuleFor(r => r.Type).IsInEnum().WithMessage("El tipo de cita no es válido.");
        RuleFor(r => r.Notes).MaximumLength(ValidationLimits.Notes)
            .WithMessage($"Las notas admiten máximo {ValidationLimits.Notes} caracteres.");
        RuleFor(r => r.Services)
            .Must(s => s.Count <= ValidationLimits.ServicesPerAppointment)
            .WithMessage($"Se admiten máximo {ValidationLimits.ServicesPerAppointment} servicios adicionales.");
        RuleForEach(r => r.Services)
            .NotEmpty().WithMessage("Hay un servicio adicional vacío.")
            .MaximumLength(ValidationLimits.ServiceName)
            .WithMessage($"Cada servicio admite máximo {ValidationLimits.ServiceName} caracteres.");
    }
}

/// <summary>Validates <see cref="CreatePatientRequest"/>. Missing required data is reported by the domain.</summary>
public sealed class CreatePatientRequestValidator : AbstractValidator<CreatePatientRequest>
{
    /// <summary>Defines the rules.</summary>
    public CreatePatientRequestValidator()
    {
        RuleFor(r => r.FullName).MaximumLength(ValidationLimits.PersonName)
            .WithMessage($"El nombre admite máximo {ValidationLimits.PersonName} caracteres.");
        RuleFor(r => r.DocumentId).MaximumLength(ValidationLimits.DocumentId)
            .WithMessage($"El documento admite máximo {ValidationLimits.DocumentId} caracteres.");
        RuleFor(r => r.Phone).MaximumLength(ValidationLimits.Phone)
            .WithMessage($"El teléfono admite máximo {ValidationLimits.Phone} caracteres.")
            .Matches(@"^[0-9+()\-\s]*$").WithMessage("El teléfono solo admite números, espacios y los signos + ( ) -.");
        RuleFor(r => r.Email).MaximumLength(ValidationLimits.Email)
            .WithMessage($"El correo admite máximo {ValidationLimits.Email} caracteres.")
            .EmailAddress().WithMessage("El correo no tiene un formato válido.")
            .When(r => !string.IsNullOrWhiteSpace(r.Email));
    }
}

/// <summary>Validates <see cref="ImportIcsRequest"/>; the 2 MB content limit is enforced by the federation service.</summary>
public sealed class ImportIcsRequestValidator : AbstractValidator<ImportIcsRequest>
{
    /// <summary>Defines the rules.</summary>
    public ImportIcsRequestValidator()
    {
        RuleFor(r => r.Source).MaximumLength(ValidationLimits.CalendarSource)
            .WithMessage($"El origen admite máximo {ValidationLimits.CalendarSource} caracteres.");
    }
}

/// <summary>Length limits shared with the EF Core column definitions.</summary>
public static class ValidationLimits
{
    /// <summary>Appointment notes.</summary>
    public const int Notes = 500;
    /// <summary>Patient full name.</summary>
    public const int PersonName = 120;
    /// <summary>Patient document id.</summary>
    public const int DocumentId = 30;
    /// <summary>Patient phone.</summary>
    public const int Phone = 30;
    /// <summary>Patient e-mail.</summary>
    public const int Email = 120;
    /// <summary>Additional service name.</summary>
    public const int ServiceName = 80;
    /// <summary>Additional services per appointment.</summary>
    public const int ServicesPerAppointment = 20;
    /// <summary>Source label of an imported calendar.</summary>
    public const int CalendarSource = 200;
}
