import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import { endpoints } from "@/services/api/endpoints";
import type { BusinessSettingsDto } from "@/types/settings.types";

export const settingsService = {
  get(): Promise<BusinessSettingsDto> {
    if (apiConfig.baseUrl) return apiClient.get(endpoints.settings);
    return Promise.resolve({ businessName: "", currency: "PKR", timezone: "" });
  },

  update(data: BusinessSettingsDto): Promise<BusinessSettingsDto> {
    return apiClient.put(endpoints.settings, data);
  },
};