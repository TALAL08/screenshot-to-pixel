import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { demoAuditLogs } from "@/services/demo/demoData";
import { paginateDemo } from "@/services/demo/list";
import type { AuditLogDto } from "@/types/audit.types";
import type { ListParams, PaginatedResponse } from "@/types/common.types";

export const auditService = {
  getAll(params: ListParams = {}): Promise<PaginatedResponse<AuditLogDto>> {
    if (apiConfig.baseUrl) return apiClient.get("/audit-logs", { params });
    return Promise.resolve(paginateDemo(demoAuditLogs, params));
  },
};