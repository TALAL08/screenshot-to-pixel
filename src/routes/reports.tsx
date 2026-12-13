import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { reportPageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/reports")({
  ssr: false,
  beforeLoad: () => requireSession("/reports"),
  loader: ({ context }) => context.queryClient.ensureQueryData(reportPageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Reports", "Review sales, purchases, and outstanding balances in Ledgerly."),
  component: ReportsRoute,
});

function ReportsRoute() {
  const { data } = useSuspenseQuery(reportPageQueryOptions());
  return <ModuleListPage module="reports" data={data} />;
}
