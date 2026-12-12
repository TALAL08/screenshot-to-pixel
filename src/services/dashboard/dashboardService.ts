import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import { demoDashboardSummary } from "@/services/demo/demoData";
import type { DashboardSummaryDto } from "@/types/common.types";

export const dashboardService = {
  getSummary(): Promise<DashboardSummaryDto> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.dashboard.summary);
    return Promise.resolve(demoDashboardSummary);
  },
};
