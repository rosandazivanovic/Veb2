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
        public const string PlanRead = "plan.read";
        public const string PlanUpdate = "plan.update";
        public const string PlanDelete = "plan.delete";
        public const string PlanDeleteAllForUser = "plan.delete_all_for_user";
        public const string PlanCleanup = "plan.cleanup";
        public const string PlanExportPdf = "plan.export_pdf";
        public const string ShareCreate = "share.create";
        public const string ShareAccess = "share.access";
        public const string ShareWrite = "share.write";
        public const string InternalSecretFailure = "internal.secret_failure";
        public const string GatewayBlockedInternal = "gateway.blocked_internal";
        public const string GatewayUpstreamError = "gateway.upstream_error";
    }

    public static class AuditOutcome
    {
        public const string Success = "success";
        public const string Failure = "failure";
        public const string Denied = "denied";
    }
}
