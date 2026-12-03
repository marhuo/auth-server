import type { OrganizationDomainDto } from '#lib/api/generated/organizationDomainDto.ts';
import {
	createOrganizationDomain,
	deleteOrganization,
	deleteOrganizationDomain,
	getOrganizationById,
	getOrganizationDomains,
	updateOrganization,
	verifyOrganizationDomain
} from '#lib/api/organizationApi.ts';

export class OrganizationDetailsModel {
	readonly id: string;

	constructor(id: string) {
		this.id = id;
	}

	private _loading = $state(true);
	get loading() {
		return this._loading;
	}

	private _notFound = $state(false);
	get notFound() {
		return this._notFound;
	}

	private _name = $state('');
	get name() {
		return this._name;
	}

	private _slug = $state('');
	get slug() {
		return this._slug;
	}

	private _suspendedAt = $state<string | null>(null);
	get suspendedAt() {
		return this._suspendedAt;
	}

	private _suspensionReason = $state<string | null>(null);
	get suspensionReason() {
		return this._suspensionReason;
	}

	private _createdAt = $state('');
	get createdAt() {
		return this._createdAt;
	}

	get isSuspended() {
		return this._suspendedAt !== null;
	}

	private _firstSignInAt = $state<string | null>(null);
	get firstSignInAt() {
		return this._firstSignInAt;
	}

	// Only an organization nobody has signed in to can be deleted (the backend checks this too).
	get canDelete() {
		return this._firstSignInAt === null;
	}

	// Verified by the organization through its product (DNS TXT record).
	private _domains = $state<OrganizationDomainDto[]>([]);
	get domains() {
		return this._domains;
	}

	load = async () => {
		this._loading = true;
		try {
			const [organization, domains] = await Promise.all([
				getOrganizationById(this.id),
				getOrganizationDomains(this.id)
			]);
			if (!organization) {
				this._notFound = true;
				return;
			}
			this._domains = domains;
			this._name = organization.name;
			this._slug = organization.slug;
			this._suspendedAt = organization.suspendedAt;
			this._suspensionReason = organization.suspensionReason;
			this._createdAt = organization.createdAt;
			this._firstSignInAt = organization.firstSignInAt;
			this._notFound = false;
		} finally {
			this._loading = false;
		}
	};

	changeName = async (name: string) => {
		await updateOrganization({ id: this.id, name, slug: this._slug });
		this._name = name;
	};

	changeSlug = async (slug: string) => {
		await updateOrganization({ id: this.id, name: this._name, slug });
		this._slug = slug;
	};

	delete = () => deleteOrganization(this.id);

	addDomain = async (name: string) => {
		const domain = await createOrganizationDomain({ organizationId: this.id, name });
		this._domains = [...this._domains, domain].sort((a, b) => a.name.localeCompare(b.name));
	};

	verifyDomain = async (domainId: string) => {
		const verified = await verifyOrganizationDomain(this.id, domainId);
		this._domains = this._domains.map((d) => (d.id === domainId ? verified : d));
	};

	deleteDomain = async (domainId: string) => {
		await deleteOrganizationDomain(this.id, domainId);
		this._domains = this._domains.filter((d) => d.id !== domainId);
	};
}
