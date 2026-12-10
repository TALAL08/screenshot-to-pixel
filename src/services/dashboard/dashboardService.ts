import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { demoDashboardSummary } from "@/services/demo/demoData";
import type { DashboardSummaryDto } from "@/types/common.types";

export const dashboardService = {
  getSummary(): Promise<DashboardSummaryDto> {
    if (apiConfig.baseUrl) return apiClient.get("/dashboard/summary");
    return Promise.resolve(demoDashboardSummary);
  },
};