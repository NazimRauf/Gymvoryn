namespace Gymvoryn.Devices.Core;

[Flags]
public enum Factors { None=0, Fingerprint=1, Face=2, Card=4, Pin=8 }
public enum EnrollmentStatus { NotEnrolled, PendingEnrollment, AwaitingDevice, SyntheticEnrollment,
    EnrolledAndVerified, RevocationPending, RevokedAndVerified, Failed, Unsupported, HardwareVerificationPending }

// Only opaque synthetic card references cross this boundary.
public sealed record EnrollmentRequest(Guid Operation, Guid Branch, Guid Mapping, int Expected, string Action,
    Factors Methods, Guid? Card = null);
public sealed record EnrollmentRecord(EnrollmentRequest Request, int Revision, EnrollmentStatus Status)
{
    public static EnrollmentRecord Apply(EnrollmentRecord? previous, EnrollmentRequest input, Factors available)
    {
        if (previous?.Request == input) return previous;
        if (input.Operation==Guid.Empty || input.Branch==Guid.Empty || input.Mapping==Guid.Empty ||
            input.Expected!=(previous?.Revision??0) || previous!=null &&
            (previous.Request.Branch!=input.Branch || previous.Request.Mapping!=input.Mapping ||
             previous.Request.Operation==input.Operation)) throw new InvalidDataException();
        var methods=input.Methods;
        if (methods==Factors.None || (methods & ~All)!=0 || methods.HasFlag(Factors.Card)!=input.Card.HasValue ||
            input.Card==Guid.Empty) throw new InvalidDataException();
        var status=input.Action switch {
            "request" when previous==null || previous.Status is EnrollmentStatus.Failed or EnrollmentStatus.Unsupported =>
                (methods & ~available)==0 ? EnrollmentStatus.PendingEnrollment : EnrollmentStatus.Unsupported,
            "simulate" when previous?.Status==EnrollmentStatus.PendingEnrollment &&
                previous.Request.Methods==methods && previous.Request.Card==input.Card && (methods & ~available)==0
                => EnrollmentStatus.SyntheticEnrollment,
            "replace" when previous?.Status==EnrollmentStatus.SyntheticEnrollment &&
                previous.Request.Methods==methods && input.Card.HasValue && previous.Request.Card!=input.Card
                => EnrollmentStatus.PendingEnrollment,
            "revoke" when previous?.Status is EnrollmentStatus.SyntheticEnrollment or EnrollmentStatus.PendingEnrollment &&
                previous.Request.Methods==methods && previous.Request.Card==input.Card => EnrollmentStatus.RevocationPending,
            _ => throw new InvalidDataException()
        };
        return new(input,checked(input.Expected+1),status);
    }
    public const Factors All=Factors.Fingerprint|Factors.Face|Factors.Card|Factors.Pin;
}
