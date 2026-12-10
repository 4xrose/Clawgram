namespace Clawgram.Core.Td;

public enum AuthStep
{
	Starting,
	WaitPhone,
	WaitCode,
	WaitPassword,
	WaitQrConfirmation,
	WaitEmail,
	WaitRegistration,
	Ready,
	LoggingOut,
	Closed
}
