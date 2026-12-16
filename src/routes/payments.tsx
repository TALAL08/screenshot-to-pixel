import { useMutation, useQueryClient, useSuspenseQuery } from "@tanstack/react-query";
import { createFileRoute } from "@tanstack/react-router";
import { useState } from "react";

import { RouteErrorState, RouteNotFoundState } from "@/components/common/route-states";
import { ModuleListPage } from "@/components/workspace/module-list-page";
import {
  fieldError,
  Field,
  FormFieldError,
  invalidInputClasses,
  RecordFormDialog,
  SelectInput,
  TextInput,
} from "@/components/workspace/record-form";
import { createPageHead } from "@/lib/page-head";
import { requireSession } from "@/services/auth/authSession";
import { paymentService } from "@/services/payment/paymentService";
import { customerService } from "@/services/customer/customerService";
import { vendorService } from "@/services/vendor/vendorService";
import { formatShortDate } from "@/utils/format";
import type { ListParams } from "@/types/common.types";
import type { PaymentCreateRequest, PaymentDto } from "@/types/payment.types";

export const Route = createFileRoute("/payments")({
  ssr: false,
  beforeLoad: () => requireSession("/payments"),
  loader: ({ context }) =>
    Promise.all([
      context.queryClient.ensureQueryData({
        queryKey: ["payments", "list"],
        queryFn: () => paymentService.getAll({}),
      }),
      context.queryClient.ensureQueryData({
        queryKey: ["customers", "list"],
        queryFn: () => customerService.getAll({}),
      }),
      context.queryClient.ensureQueryData({
        queryKey: ["vendors", "list"],
        queryFn: () => vendorService.getAll({}),
      }),
    ]),
  pendingMs: 300,
  pendingMinMs: 200,
  pendingComponent: () => <div className="min-h-screen bg-background" />,
  errorComponent: RouteErrorState,
  notFoundComponent: RouteNotFoundState,
  head: createPageHead("Payments", "Record money received from customers and paid to vendors."),
  component: PaymentsRoute,
});

const methods = ["Bank transfer", "Card", "Cash", "Cheque"] as const;

type PaymentValues = {
  partyType: PaymentCreateRequest["partyType"];
  partyId: string;
  paymentDate: string;
  method: PaymentCreateRequest["method"];
  amount: string;
};

type PaymentErrors = Partial<Record<keyof PaymentValues, string>>;

function validatePayment(values: PaymentValues): PaymentErrors {
  const errors: PaymentErrors = {};
  if (!values.partyId) errors.partyId = `Choose a ${values.partyType.toLowerCase()}.`;
  if (!values.paymentDate) errors.paymentDate = "Payment date is required.";
  else if (values.paymentDate > new Date().toISOString().slice(0, 10))
    errors.paymentDate = "Payment date cannot be in the future.";
  if (!(Number(values.amount) > 0)) errors.amount = "Amount must be greater than zero.";
  return errors;
}

function PaymentsRoute() {
  const queryClient = useQueryClient();
  const [listParams] = useState<ListParams>({});
  const { data } = useSuspenseQuery({
    queryKey: ["payments", "list", listParams],
    queryFn: () => paymentService.getAll(listParams),
  });
  const { data: customers } = useSuspenseQuery({
    queryKey: ["customers", "list", {}],
    queryFn: () => customerService.getAll({}),
  });
  const { data: vendors } = useSuspenseQuery({
    queryKey: ["vendors", "list", {}],
    queryFn: () => vendorService.getAll({}),
  });

  const [formOpen, setFormOpen] = useState(false);
  const [values, setValues] = useState({
    partyType: "Customer" as PaymentCreateRequest["partyType"],
    partyId: "",
    paymentDate: new Date().toISOString().slice(0, 10),
    method: "Bank transfer" as PaymentCreateRequest["method"],
    amount: "",
  });
  const [errors, setErrors] = useState<PaymentErrors>({});

  const record = useMutation({
    mutationFn: (request: PaymentCreateRequest) => paymentService.create(request),
    onSuccess: async () => {
      setFormOpen(false);
      await queryClient.invalidateQueries({ queryKey: ["payments"] });
      await queryClient.invalidateQueries({ queryKey: ["customers"] });
      await queryClient.invalidateQueries({ queryKey: ["vendors"] });
      await queryClient.invalidateQueries({ queryKey: ["dashboard"] });
    },
  });

  function openAdd() {
    setValues({
      partyType: "Customer",
      partyId: "",
      paymentDate: new Date().toISOString().slice(0, 10),
      method: "Bank transfer",
      amount: "",
    });
    setErrors({});
    setFormOpen(true);
  }

  function bind<K extends "partyId" | "paymentDate" | "amount" | "method" | "partyType">(key: K) {
    return {
      value: values[key] as string,
      className: errors[key] ? invalidInputClasses : undefined,
      onChange: (event: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) => {
        const next = event.target.value;
        setValues((previous) => {
          const updated = { ...previous, [key]: next };
          setErrors((prev) => ({ ...prev, [key]: validatePayment(updated)[key] }));
          return updated;
        });
      },
    };
  }

  const parties = values.partyType === "Customer" ? customers.items : vendors.items;

  function submit() {
    const nextErrors = validatePayment(values);
    setErrors(nextErrors);
    if (Object.values(nextErrors).some(Boolean)) return;
    record.mutate({
      partyId: values.partyId,
      partyType: values.partyType,
      paymentDate: values.paymentDate,
      method: values.method,
      amount: Number(values.amount) || 0,
    });
  }

  return (
    <>
      <ModuleListPage
        crud={{
          addLabel: "Record payment",
          onAdd: openAdd,
        }}
        data={{
          total: data.total,
          rows: data.items.map((payment) => ({
            id: payment.id,
            primary: payment.reference,
            secondary: payment.partyName,
            reference: `${payment.partyType} · ${payment.method}`,
            activity: formatShortDate(payment.paymentDate),
            status: payment.status,
            amount: payment.amount,
          })),
        }}
        module="payments"
      />

      <RecordFormDialog
        description="Record money received from a customer or paid to a vendor."
        error={record.error?.message ?? null}
        onOpenChange={(open) => {
          setFormOpen(open);
          if (!open) {
            record.reset();
            setErrors({});
          }
        }}
        onSubmit={submit}
        open={formOpen}
        pending={record.isPending}
        pendingLabel="Recording…"
        submitLabel="Record payment"
        title="Record a payment"
      >
        <Field id="payment-party-type" label="Payment with">
          <SelectInput
            id="payment-party-type"
            onChange={(event) =>
              setValues((previous) => ({
                ...previous,
                partyType: event.target.value as PaymentCreateRequest["partyType"],
                partyId: "",
              }))
            }
            value={values.partyType}
          >
            <option value="Customer">Received from a customer</option>
            <option value="Vendor">Paid to a vendor</option>
          </SelectInput>
        </Field>
        <Field id="payment-party" label={values.partyType === "Customer" ? "Customer" : "Vendor"}>
          <SelectInput id="payment-party" {...bind("partyId")}>
            <option value="">Choose a {values.partyType.toLowerCase()}…</option>
            {parties.map((party) => (
              <option key={party.id} value={party.id}>
                {party.company || party.name}
              </option>
            ))}
          </SelectInput>
          <FormFieldError id="payment-party-error" message={fieldError(errors.partyId)} />
        </Field>
        <Field id="payment-date" label="Payment date">
          <TextInput id="payment-date" type="date" {...bind("paymentDate")} />
          <FormFieldError id="payment-date-error" message={fieldError(errors.paymentDate)} />
        </Field>
        <Field id="payment-method" label="Method">
          <SelectInput id="payment-method" {...bind("method")}>
            {methods.map((method) => (
              <option key={method} value={method}>
                {method}
              </option>
            ))}
          </SelectInput>
        </Field>
        <Field id="payment-amount" label="Amount">
          <TextInput id="payment-amount" min="0.01" step="0.01" type="number" {...bind("amount")} />
          <FormFieldError id="payment-amount-error" message={fieldError(errors.amount)} />
        </Field>
      </RecordFormDialog>
    </>
  );
}
