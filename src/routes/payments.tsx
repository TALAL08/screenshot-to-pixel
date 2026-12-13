import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { paymentPageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/payments")({
  ssr: false,
  beforeLoad: () => requireSession("/payments"),
  loader: ({ context }) => context.queryClient.ensureQueryData(paymentPageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Payments", "Review customer receipts and vendor payments in Ledgerly."),
  component: PaymentsRoute,
});

function PaymentsRoute() {
  const { data } = useSuspenseQuery(paymentPageQueryOptions());
  return <ModuleListPage module="payments" data={data} />;
}
