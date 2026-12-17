namespace TravelPlanner.Auditing
{
    public static class AuditActions
    {
        public const string AuthLogin = "auth.login";
        public const string AuthLockout = "auth.lockout";
        public const string AuthRegister = "auth.register";
        public const string AccessUnauthorized = "access.unauthorized";
        public const string AccessForbidden = "access.forbidden";
        public const string UserRoleChange = "user.role_change";
        public const string UserDelete = "user.delete";
        public const string PlanCreate = "plan.create";
        public const string PlanRead = "plan.read";
        public const string PlanUpdate = "plan.update";
        public const string PlanDelete = "plan.delete";
        public const string PlanDeleteAllForUser = "plan.delete_all_for_user";
        public const string PlanCleanup = "plan.cleanup";
        public const string PlanExportPdf = "plan.export_pdf";

        // Izmjene sadrzaja plana (ko je sta promijenio). Upisuju se samo ID-jevi, nikad sadrzaj polja.
        public const string ActivityCreate = "activity.create";
        public const string ActivityUpdate = "activity.update";
        public const string ActivityDelete = "activity.delete";
        public const string DestinationCreate = "destination.create";
        public const string DestinationUpdate = "destination.update";
        public const string DestinationDelete = "destination.delete";
        public const string ExpenseCreate = "expense.create";
        public const string ExpenseUpdate = "expense.update";
        public const string ExpenseDelete = "expense.delete";
        public const string ChecklistCreate = "checklist.create";
        public const string ChecklistUpdate = "checklist.update";
        public const string ChecklistDelete = "checklist.delete";
        public const string ShareCreate = "share.create";
        public const string ShareRevoke = "share.revoke";
        public const string ShareAccess = "share.access";
        public const string ShareWrite = "share.write";
        public const string InternalSecretFailure = "internal.secret_failure";
        public const string GatewayBlockedInternal = "gateway.blocked_internal";
        public const string GatewayUpstreamError = "gateway.upstream_error";
        public const string GatewayRateLimited = "gateway.rate_limited";

        // Zdravlje servisa: neobradjena greska (HTTP 5xx) i periodicni znak zivota za pravilo R12.
        public const string ServiceError = "service.error";
        public const string ServiceHeartbeat = "service.heartbeat";
    }

    public static class AuditOutcome
    {
        public const string Success = "success";
        public const string Failure = "failure";
        public const string Denied = "denied";
    }
}
