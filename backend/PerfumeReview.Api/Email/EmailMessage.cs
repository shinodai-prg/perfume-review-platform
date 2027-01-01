namespace PerfumeReview.Api.Email;

// 送るメールの中身。本文はテキストだけにする（OTP を届けるだけなので、HTML は作らない。ADR0008）
public record EmailMessage(string To, string Subject, string TextBody);
