import { useEffect, useState } from "react";
import { auth } from "./auth";
import { decodeJwt } from "./jwt";

type Organization = { id: string; name: string };

export default function OrganizationSelect() {
  const [organizations, setOrganizations] = useState<Organization[]>([]);
  const [currentOrganizationId, setCurrentOrganizationId] = useState("");

  useEffect(() => {
    auth.getUser().then((user) => {
      if (!user) return;
      const claims = decodeJwt(user.access_token);
      setCurrentOrganizationId(claims.org_id ?? "");
      setOrganizations((user.profile.organizations as Organization[] | undefined) ?? []);
    });
  }, []);

  const switchOrganization = (organizationId: string) => {
    if (organizationId && organizationId !== currentOrganizationId) {
      auth.signinRedirect({ extraQueryParams: { organization: organizationId } });
    }
  };

  return (
    <label>
      Organisaatio:{" "}
      <select value={currentOrganizationId} onChange={(e) => switchOrganization(e.target.value)}>
        {organizations.map((t) => (
          <option key={t.id} value={t.id}>
            {t.name}
          </option>
        ))}
      </select>
    </label>
  );
}
