import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { customerPageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/customers")({
  ssr: false,
  beforeLoad: () => requireSession("/customers"),
  loader: ({ context }) => context.queryClient.ensureQueryData(customerPageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Customers", "Review customer records and balances in Ledgerly."),
  component: CustomersRoute,
});

function CustomersRoute() {
  const { data } = useSuspenseQuery(customerPageQueryOptions());
  return <ModuleListPage module="customers" data={data} />;
}
