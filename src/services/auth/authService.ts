import { apiClient } from "@/services/api/apiClient";
import type { AuthLoginRequest, AuthTokenResponse } from "@/types/auth.types";

export const authService = {
  login(data: AuthLoginRequest): Promise<AuthTokenResponse> {
    return apiClient.post("/auth/login", data);
  },

  refreshToken(refreshToken: string): Promise<AuthTokenResponse> {
    return apiClient.post("/auth/refresh-token", { refreshToken });
  },
};