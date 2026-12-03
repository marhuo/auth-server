import { getClientPagedList } from '#lib/api/clientApi.ts';
import type { KeysetPagedListDto } from '#lib/api/generated/index.ts';
import { getResourceServerMapByIds } from '#lib/api/resourceServerApi.ts';
import { getOrganizationMapByIds } from '#lib/api/organizationApi.ts';
import { clientTypeLabel } from '#lib/models/clientTypes.ts';
import { PagedListBase } from '#lib/models/PagedList.svelte.ts';

export interface ClientScope {
	scopeId: string;
	scopeName: string;
}
export interface ClientListItem {
	id: string;
	displayName: string;
	typeLabel: string;
	targetResourceServerId: string;
	targetResourceServerName: string;
	organizationId: string | null;
	organizationName: string | null;
}

export class ClientListModel extends PagedListBase<ClientListItem> {
	protected async fetch(): Promise<KeysetPagedListDto<ClientListItem>> {
		const page = await getClientPagedList({
			after: this.currentPageCursor,
			pageSize: this.pageSize,
			searchTerm: this.searchTerm || null
		});

		const resourceServerIds = page.items.map((c) => c.targetResourceServerId);
		const resourceServerMap = await getResourceServerMapByIds(resourceServerIds);

		const organizationIds = page.items
			.filter((c) => c.organizationId !== null)
			.map((c) => c.organizationId!);
		const organizationMap = await getOrganizationMapByIds(organizationIds);

		const items: ClientListItem[] = page.items.map((dto) => ({
			id: dto.id,
			displayName: dto.displayName,
			typeLabel: clientTypeLabel(dto.type),
			targetResourceServerId: dto.targetResourceServerId,
			targetResourceServerName:
				resourceServerMap.get(dto.targetResourceServerId)?.displayName ?? '',
			organizationId: dto.organizationId,
			organizationName: dto.organizationId
				? (organizationMap.get(dto.organizationId)?.name ?? null)
				: null
		}));
		return { ...page, items };
	}
}
