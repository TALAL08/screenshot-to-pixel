import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { vendorPageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/vendors")({
  ssr: false,
  beforeLoad: () => requireSession("/vendors"),
  loader: ({ context }) => context.queryClient.ensureQueryData(vendorPageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Vendors", "Review vendor records and amounts due in Ledgerly."),
  component: VendorsRoute,
});

function VendorsRoute() {
  const { data } = useSuspenseQuery(vendorPageQueryOptions());
  return <ModuleListPage module="vendors" data={data} />;
}
