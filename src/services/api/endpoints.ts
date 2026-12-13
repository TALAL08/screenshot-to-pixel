export const endpoints = {
  auth: {
    login: "/auth/login",
    refreshToken: "/auth/refresh-token",
    logout: "/auth/logout",
  },
  customers: {
    list: "/customers",
    byId: (id: string) => `/customers/${id}`,
    ledger: (id: string) => `/customers/${id}/ledger`,
  },
  vendors: {
    list: "/vendors",
    byId: (id: string) => `/vendors/${id}`,
    ledger: (id: string) => `/vendors/${id}/ledger`,
  },
  products: {
    list: "/products",
    byId: (id: string) => `/products/${id}`,
  },
  sales: {
    list: "/sales",
    byId: (id: string) => `/sales/${id}`,
  },
  purchases: {
    list: "/purchases",
    byId: (id: string) => `/purchases/${id}`,
  },
  payments: {
    list: "/payments",
  },
  dashboard: {
    summary: "/dashboard/summary",
  },
  reports: {
    sales: "/reports/sales",
    purchases: "/reports/purchases",
    outstanding: "/reports/outstanding",
  },
  settings: "/settings",
  users: {
    current: "/users/me",
  },
  auditLogs: "/audit-logs",
} as const;
