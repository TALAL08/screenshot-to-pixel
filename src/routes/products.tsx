import { useMutation, useQueryClient, useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";
import { useState } from "react";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { DeleteRecordDialog, useDeleteRecord } from "@/components/workspace/delete-record-dialog";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import { Field, RecordFormDialog, TextInput } from "@/components/workspace/record-form";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { productService } from "@/services/product/productService";
import type { ListParams } from "@/types/common.types";
import type { ProductCreateRequest, ProductDto } from "@/types/product.types";

export const Route = createFileRoute("/products")({
  ssr: false,
  beforeLoad: () => requireSession("/products"),
  loader: ({ context }) =>
    context.queryClient.ensureQueryData({
      queryKey: ["products", "list"],
      queryFn: () => productService.getAll({}),
    }),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Products", "Manage your catalog, stock levels, and selling prices."),
  component: ProductsRoute,
});

type ProductFormValues = Omit<
  ProductCreateRequest,
  "stockQuantity" | "reorderLevel" | "unitPrice"
> & {
  stockQuantity: string;
  reorderLevel: string;
  unitPrice: string;
};

function toValues(product?: ProductDto): ProductFormValues {
  return {
    name: product?.name ?? "",
    sku: product?.sku ?? "",
    category: product?.category ?? "",
    stockQuantity: product ? String(product.stockQuantity) : "0",
    reorderLevel: product ? String(product.reorderLevel) : "0",
    unitPrice: product ? String(product.unitPrice) : "0",
  };
}

function ProductsRoute() {
  const queryClient = useQueryClient();
  const [listParams] = useState<ListParams>({});
  const { data } = useSuspenseQuery({
    queryKey: ["products", "list", listParams],
    queryFn: () => productService.getAll(listParams),
  });

  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<ProductDto | undefined>(undefined);
  const [values, setValues] = useState<ProductFormValues>(() => toValues());
  const deleteState = useDeleteRecord();

  const save = useMutation({
    mutationFn: (request: ProductCreateRequest) =>
      editing ? productService.update(editing.id, request) : productService.create(request),
    onSuccess: async () => {
      setFormOpen(false);
      await queryClient.invalidateQueries({ queryKey: ["products"] });
    },
  });

  const remove = useMutation({
    mutationFn: (id: string) => productService.delete(id),
    onSuccess: async () => {
      deleteState.close();
      await queryClient.invalidateQueries({ queryKey: ["products"] });
    },
  });

  function openAdd() {
    setEditing(undefined);
    setValues(toValues());
    setFormOpen(true);
  }

  function openEdit(id: string) {
    const product = data.items.find((item) => item.id === id);
    if (!product) return;
    setEditing(product);
    setValues(toValues(product));
    setFormOpen(true);
  }

  function bind<K extends keyof ProductFormValues>(key: K) {
    return {
      value: values[key] as string,
      onChange: (event: React.ChangeEvent<HTMLInputElement>) =>
        setValues((previous) => ({ ...previous, [key]: event.target.value })),
    };
  }

  function submit() {
    const request: ProductCreateRequest = {
      name: values.name.trim(),
      sku: values.sku.trim(),
      category: values.category.trim(),
      stockQuantity: Math.max(0, Math.floor(Number(values.stockQuantity) || 0)),
      reorderLevel: Math.max(0, Math.floor(Number(values.reorderLevel) || 0)),
      unitPrice: Number(values.unitPrice) || 0,
    };
    save.mutate(request);
  }

  return (
    <>
      <ModuleListPage
        crud={{
          addLabel: "Add product",
          onAdd: openAdd,
          onEdit: openEdit,
          onDelete: deleteState.openFor,
        }}
        data={{
          total: data.total,
          rows: data.items.map((product) => ({
            id: product.id,
            primary: product.name,
            secondary: product.sku,
            reference: product.category,
            activity: `${product.stockQuantity} units in stock`,
            status: product.status,
            amount: product.unitPrice,
          })),
        }}
        module="products"
      />

      <RecordFormDialog
        description={
          editing
            ? "Update the product's details, stock, and price."
            : "Add a new product to your catalog with stock and a selling price."
        }
        error={save.error?.message ?? null}
        onOpenChange={(open) => {
          setFormOpen(open);
          if (!open) save.reset();
        }}
        onSubmit={submit}
        open={formOpen}
        pending={save.isPending}
        pendingLabel="Saving…"
        submitLabel={editing ? "Save changes" : "Add product"}
        title={editing ? "Edit product" : "New product"}
      >
        <Field id="product-name" label="Name">
          <TextInput id="product-name" placeholder="Ceramic Pour-over Set" {...bind("name")} />
        </Field>
        <Field hint="Unique code used to track the item." id="product-sku" label="SKU">
          <TextInput id="product-sku" placeholder="KIT-POUR-01" {...bind("sku")} />
        </Field>
        <Field hint="Optional grouping, e.g. Kitchen." id="product-category" label="Category">
          <TextInput id="product-category" placeholder="Kitchen" {...bind("category")} />
        </Field>
        <Field id="product-stock" label="Stock quantity">
          <TextInput id="product-stock" min="0" step="1" type="number" {...bind("stockQuantity")} />
        </Field>
        <Field
          hint="Stock level that triggers a low-stock warning."
          id="product-reorder"
          label="Reorder level"
        >
          <TextInput
            id="product-reorder"
            min="0"
            step="1"
            type="number"
            {...bind("reorderLevel")}
          />
        </Field>
        <Field id="product-price" label="Unit price">
          <TextInput id="product-price" min="0" step="0.01" type="number" {...bind("unitPrice")} />
        </Field>
      </RecordFormDialog>

      <DeleteRecordDialog
        error={remove.error?.message ?? null}
        onDelete={() => {
          if (deleteState.target) remove.mutate(deleteState.target.id);
        }}
        onOpenChange={(open) => {
          if (!open) {
            deleteState.close();
            remove.reset();
          }
        }}
        open={deleteState.open}
        pending={remove.isPending}
        recordLabel={deleteState.target?.label ?? "record"}
      />
    </>
  );
}
