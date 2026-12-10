import { apiClient } from "@/services/api/apiClient";
import { apiConfig } from "@/services/api/apiConfig";
import type { UserProfileDto } from "@/types/user.types";

export const userService = {
  getCurrent(): Promise<UserProfileDto> {
    if (apiConfig.baseUrl) return apiClient.get("/users/me");
    return Promise.resolve({ id: "owner", displayName: "Business owner", email: "" });
  },

  updateCurrent(data: Pick<UserProfileDto, "displayName" | "email">): Promise<UserProfileDto> {
    return apiClient.put("/users/me", data);
  },
};