import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { purchasePageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/purchases")({
  ssr: false,
  beforeLoad: () => requireSession("/purchases"),
  loader: ({ context }) => context.queryClient.ensureQueryData(purchasePageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Purchases", "Review purchase orders and supplier deliveries in Ledgerly."),
  component: PurchasesRoute,
});

function PurchasesRoute() {
  const { data } = useSuspenseQuery(purchasePageQueryOptions());
  return <ModuleListPage module="purchases" data={data} />;
}
