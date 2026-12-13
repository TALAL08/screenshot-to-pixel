import { useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { productPageQueryOptions } from "@/services/workspace/queryOptions";

export const Route = createFileRoute("/products")({
  ssr: false,
  beforeLoad: () => requireSession("/products"),
  loader: ({ context }) => context.queryClient.ensureQueryData(productPageQueryOptions()),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Products", "Review your Ledgerly product catalog and current stock."),
  component: ProductsRoute,
});

function ProductsRoute() {
  const { data } = useSuspenseQuery(productPageQueryOptions());
  return <ModuleListPage module="products" data={data} />;
}
