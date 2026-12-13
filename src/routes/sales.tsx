import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { salesPageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/sales")({
  ssr: false,
  beforeLoad: () => requireSession("/sales"),
  loader: ({ context }) => context.queryClient.ensureQueryData(salesPageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Sales", "Review customer invoices and sales activity in Ledgerly."),
  component: SalesRoute,
});

function SalesRoute() {
  const { data } = useSuspenseQuery(salesPageQueryOptions());
  return <ModuleListPage module="sales" data={data} />;
}
