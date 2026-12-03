import type { UserDtoStatuses } from '#lib/api/generated/index.ts';
import { getRolesByIds } from '#lib/api/roleApi.ts';
import { getOrganizationsByIds } from '#lib/api/organizationApi.ts';
import { getUserPagedList } from '#lib/api/userApi.ts';
import { PagedListBase } from '#lib/models/PagedList.svelte.ts';
import { distinct, toMap } from '#lib/utils/collectionUtils.ts';

export interface UserListRole {
	roleId: string;
	roleName: string;
	roleDescription: string;
	organizationId: string | null;
	organizationName: string | null;
}

export interface UserListItem {
	id: string;
	email: string;
	status: UserDtoStatuses;
	// Locked by an admin.
	locked: boolean;
	roles: UserListRole[];
}

// Users with their roles. Used by the users page (all users) and the organization details page (the users
// of one organization).
export class UserListModel extends PagedListBase<UserListItem> {
	// Null lists all users; otherwise only the users who have a role in this organization.
	private readonly organizationId: string | null;

	constructor(organizationId: string | null) {
		super();
		this.organizationId = organizationId;
	}

	protected async fetch() {
		const page = await getUserPagedList({
			after: this.currentPageCursor,
			pageSize: this.pageSize,
			searchTerm: this.searchTerm || null,
			organizationId: this.organizationId
		});

		const userRoles = page.items.flatMap((user) => user.userRoles);
		const roles = await getRolesByIds(distinct(userRoles.map((ur) => ur.roleId)));
		const organizations = await getOrganizationsByIds(
			distinct(userRoles.filter((ur) => ur.organizationId).map((ur) => ur.organizationId!))
		);

		const roleMap = toMap(
			roles,
			(r) => r.id,
			(r) => r
		);
		const organizationMap = toMap(
			organizations,
			(t) => t.id,
			(t) => t
		);

		const items: UserListItem[] = page.items.map((user) => ({
			id: user.id,
			email: user.email,
			status: user.status,
			locked: user.locked,
			roles: user.userRoles.map((ur) => ({
				roleId: ur.roleId,
				roleName: roleMap.get(ur.roleId)?.name ?? ur.roleId,
				roleDescription: roleMap.get(ur.roleId)?.description ?? '',
				organizationId: ur.organizationId,
				organizationName: ur.organizationId
					? (organizationMap.get(ur.organizationId)?.name ?? null)
					: null
			}))
		}));

		return { ...page, items };
	}
}
